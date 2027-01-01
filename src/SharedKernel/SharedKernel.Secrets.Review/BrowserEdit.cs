using System.Globalization;
using System.Runtime.InteropServices;
using SharedKernel.Processes;
using Terminal.Gui.App;

namespace SharedKernel.Secrets.Review;

/// <summary>Runs a document review after the browser has released the terminal.</summary>
public static class BrowserEdit
{
    /// <summary>Returns the browser status after reviewing one selected document.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task<string> Open(SecretsRepository repository, string file, string? identity, Func<string, string?> getEnvironmentVariable, string toolAssembly, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(toolAssembly);
        if (identity is null)
        {
            return "Supply --identity or SOPS_AGE_KEY_FILE to open encrypted content.";
        }

        using var report = new StringWriter(CultureInfo.InvariantCulture);
        if (file.EndsWith(".age", StringComparison.OrdinalIgnoreCase))
        {
            var key = AgeIdentityRef.Create(identity);
            if (key.IsFailure)
            {
                return key.ErrorDetails?.Detail ?? "The age identity path is invalid.";
            }

            int ageResult = await AgeBrowserEditor.Run(repository, file, key.Value,
                (title, reveal) => ReviewText(title, reveal, ct), report, ct).ConfigureAwait(false);
            return Status(ageResult, report);
        }

        var command = EditorProgram(toolAssembly);
        if (command is null)
        {
            return "The current secrets executable could not be located.";
        }

        var settings = Settings(getEnvironmentVariable, file, identity, command.Value.Executable) with { EditorArguments = command.Value.Arguments };
        int result = await repository.Edit(settings, report, report, ct).ConfigureAwait(false);
        return Status(result, report);
    }

    /// <summary>Reviews the existing ordered policy and conditionally replaces it after confirmation.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task<string> Rules(SecretsRepository repository, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repository);
        using var report = new StringWriter(CultureInfo.InvariantCulture);
        int result = await CreationRuleBrowserEditor.Run(repository,
            (title, text) => ReviewText(title, () => text, ct), report, ct).ConfigureAwait(false);
        return Status(result, report);
    }

    private static string Status(int result, StringWriter report) =>
        result == ToolExitCodes.Success ? "Returned from document review." : report.ToString().TrimEnd();

    // SOPS starts the editor in an isolated environment. Use the already-running framework's host
    // even when an apphost located it through DOTNET_ROOT, which is intentionally absent in the child.
    private static (string Executable, string[] Arguments)? EditorProgram(string assembly)
    {
        if (Environment.ProcessPath is not { } processPath)
        {
            return null;
        }

        var shared = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent?.Parent;
        if (shared?.Name == "shared" && shared.Parent is { } sdk)
        {
            string host = Path.Combine(sdk.FullName, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            if (File.Exists(host) && File.Exists(assembly))
            {
                return (host, [assembly, BufferEditor.Switch]);
            }
        }

        // WHY: A self-contained executable carries its runtime beside or inside the executable itself.
        return (processPath, [BufferEditor.Switch]);
    }

    /// <summary>Builds the SOPS edit request with the operator’s private temporary root and terminal environment.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static EditSettings Settings(Func<string, string?> getEnvironmentVariable, string file, string identity, string editor)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(editor);
        var runtime = getEnvironmentVariable("XDG_RUNTIME_DIR");
        return new EditSettings
        {
            File = file,
            IdentityPath = identity,
            Editor = editor,
            TemporaryRoot = runtime is not null && Path.IsPathFullyQualified(runtime) ? runtime : "/dev/shm",
            TerminalEnvironment = EditSettings.TerminalVariableNames
                .Select(name => (Name: name, Value: getEnvironmentVariable(name)))
                .Where(static variable => !string.IsNullOrEmpty(variable.Value))
                .ToDictionary(static variable => variable.Name, static variable => variable.Value!, StringComparer.Ordinal),
        };
    }

    /// <summary>Opens the masked editor on the current terminal and returns only a confirmed change.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static string? ReviewText(string title, Func<string> reveal)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(reveal);
        return ReviewText(title, reveal, CancellationToken.None);
    }

    private static string? ReviewText(string title, Func<string> reveal, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using IApplication app = Application.Create();
        app.Init();
        using var window = new SecretTextWindow(title, reveal);
        using var registration = ct.Register(() => app.Invoke(() => app.RequestStop(window)));
        ct.ThrowIfCancellationRequested();
        app.Run(window, null);
        ct.ThrowIfCancellationRequested();
        return window.Finish();
    }
}
