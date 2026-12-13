using System.Globalization;
using System.Runtime.InteropServices;
using SharedKernel.Processes;
using Terminal.Gui.App;

namespace SharedKernel.Secrets.Tool;

/// <summary>Runs a document review after the browser has released the terminal.</summary>
internal static class BrowserEdit
{
    /// <summary>Returns the browser status after reviewing one selected document.</summary>
    internal static async Task<string> Open(SecretsRepository repository, string file, string? identity, SecretsEnvironment environment, CancellationToken cancellationToken)
    {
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
                (title, reveal) => ReviewText(title, reveal, cancellationToken), report, cancellationToken).ConfigureAwait(false);
            return Status(ageResult, report);
        }

        var command = EditorProgram();
        if (command is null)
        {
            return "The current secrets executable could not be located.";
        }

        var settings = Settings(environment, file, identity, command.Value.Executable) with { EditorArguments = command.Value.Arguments };
        int result = await repository.Edit(settings, report, report, cancellationToken).ConfigureAwait(false);
        return Status(result, report);
    }

    /// <summary>Reviews the existing ordered policy and conditionally replaces it after confirmation.</summary>
    internal static async Task<string> Rules(SecretsRepository repository, CancellationToken cancellationToken)
    {
        using var report = new StringWriter(CultureInfo.InvariantCulture);
        int result = await CreationRuleBrowserEditor.Run(repository,
            (title, text) => ReviewText(title, () => text, cancellationToken), report, cancellationToken).ConfigureAwait(false);
        return Status(result, report);
    }

    private static string Status(int result, StringWriter report) =>
        result == ToolExitCodes.Success ? "Returned from document review." : report.ToString().TrimEnd();

    // SOPS starts the editor in an isolated environment. Use the already-running framework's host
    // even when an apphost located it through DOTNET_ROOT, which is intentionally absent in the child.
    private static (string Executable, string[] Arguments)? EditorProgram()
    {
        if (Environment.ProcessPath is not { } processPath)
        {
            return null;
        }

        var shared = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory()).Parent?.Parent;
        if (shared?.Name == "shared" && shared.Parent is { } sdk)
        {
            string host = Path.Combine(sdk.FullName, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            string assembly = Path.Combine(AppContext.BaseDirectory, "SharedKernel.Secrets.Tool.dll");
            if (File.Exists(host) && File.Exists(assembly))
            {
                return (host, [assembly, BufferEditor.Switch]);
            }
        }

        // A self-contained executable carries its runtime beside or inside the executable itself.
        return (processPath, [BufferEditor.Switch]);
    }

    /// <summary>Builds the SOPS edit request with the operator’s private temporary root and terminal environment.</summary>
    internal static EditSettings Settings(SecretsEnvironment environment, string file, string identity, string editor)
    {
        var runtime = environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return new EditSettings
        {
            File = file,
            IdentityPath = identity,
            Editor = editor,
            TemporaryRoot = runtime is not null && Path.IsPathFullyQualified(runtime) ? runtime : "/dev/shm",
            TerminalEnvironment = EditSettings.TerminalVariableNames
                .Select(name => (Name: name, Value: environment.GetEnvironmentVariable(name)))
                .Where(static variable => !string.IsNullOrEmpty(variable.Value))
                .ToDictionary(static variable => variable.Name, static variable => variable.Value!, StringComparer.Ordinal),
        };
    }

    /// <summary>Opens the masked editor on the current terminal and returns only a confirmed change.</summary>
    internal static string? ReviewText(string title, Func<string> reveal) =>
        ReviewText(title, reveal, CancellationToken.None);

    private static string? ReviewText(string title, Func<string> reveal, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using IApplication app = Application.Create();
        app.Init();
        using var window = new SecretTextWindow(title, reveal);
        using var registration = cancellationToken.Register(() => app.Invoke(() => app.RequestStop(window)));
        cancellationToken.ThrowIfCancellationRequested();
        app.Run(window, null);
        cancellationToken.ThrowIfCancellationRequested();
        return window.Finish();
    }
}
