using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Asks Git how it reads a configuration. Git gets no variable of the caller except the home directory, and a repository that does not exist,
/// so it reads only the configuration that it is asked about.
/// </summary>
/// <param name="home">The home directory.</param>
internal sealed class GitProgram(string home)
{
    /// <summary>Gets the longest that one Git command may run.</summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets where the settings for a question about a credential helper are.</summary>
    public ScratchDirectory Scratch { get; init; } = ScratchDirectory.Default;

    /// <summary>Gets the home directory.</summary>
    public string Home { get; } = home;

    /// <summary>Gets the absolute path of Git, or <see langword="null"/> when it is missing.</summary>
    public string? Executable { get; init; } = Find();

    /// <summary>Lists every entry of a text as Git reads it, without the files that it includes.</summary>
    /// <returns>The entries as <c>key\nvalue</c>, or <see langword="null"/> when Git cannot read the text.</returns>
    public async Task<string[]?> List(ReadOnlyMemory<byte> text, CancellationToken cancellationToken) =>
        await Ask(null, text, ["--list"], cancellationToken).ConfigureAwait(false);

    /// <summary>Asks <c>git config</c> about a file or a text.</summary>
    /// <param name="file">The file, or <see langword="null"/> for the text.</param>
    /// <param name="text">The text.</param>
    /// <param name="arguments">The question.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>The answer, which is empty when nothing matches, or <see langword="null"/> when Git cannot read the configuration.</returns>
    public async Task<string[]?> Ask(string? file, ReadOnlyMemory<byte> text, string[] arguments, CancellationToken cancellationToken)
    {
        var (exitCode, output, _) = await Config(file, text, arguments, cancellationToken).ConfigureAwait(false);
        return exitCode switch
        {
            0 => output.Split('\0', StringSplitOptions.RemoveEmptyEntries),
            1 => [],
            _ => null,
        };
    }

    /// <summary>Asks <c>git config</c> about a file, and returns why Git refuses the answer, or <see langword="null"/>.</summary>
    public async Task<string?> Refusal(string file, string[] arguments, CancellationToken cancellationToken)
    {
        var (exitCode, _, error) = await Config(file, default, arguments, cancellationToken).ConfigureAwait(false);
        return exitCode == 0 ? null : Reason(error) ?? string.Create(CultureInfo.InvariantCulture, $"Git exited with {exitCode}");
    }

    /// <summary>Checks that Git can get a question about credential helpers.</summary>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <exception cref="InvalidOperationException">Git ignores the settings that it is given, and would run the helpers of the user.</exception>
    public async Task RequireGivenConfiguration(CancellationToken cancellationToken)
    {
        var (_, output, _) = await Run(Start(["--version"]), default, "its version", cancellationToken).ConfigureAwait(false);
        if (!GitVersion.ReadsGivenConfiguration(output))
        {
            throw new InvalidOperationException("Git 2.32 or later is needed to find the place of the credential helper. An older one would run the helpers of the user.");
        }
    }

    /// <summary>
    /// Runs <c>git credential fill</c> for an address with exactly the given settings. A key can have a password, so the settings are in a
    /// temporary file that only the owner can read, and neither in an argument nor in a variable, which the programs that Git starts get too.
    /// </summary>
    /// <returns>Whether Git answered, and its error output.</returns>
    /// <exception cref="InvalidOperationException">Another account could replace the file.</exception>
    public async Task<(bool IsAnswered, string Error)> Fill(
        string address, IReadOnlyList<(string Key, string Value)> settings, CancellationToken cancellationToken) => await Scratch.Use(async directory =>
    {
        var file = Path.Join(directory, "config");
        SecureFile.WriteAllText(file, string.Concat(settings.Select(static setting => GitText.Entry(setting.Key, setting.Value))), overwrite: false, cancellationToken);
        var start = Start(["credential", "fill"]);
        start.Environment["GIT_CONFIG_GLOBAL"] = file;
        var (exitCode, _, error) = await Run(start, Encoding.UTF8.GetBytes($"url={address}\n\n"), "the credential settings", cancellationToken).ConfigureAwait(false);
        return (exitCode == 0, error);
    }).ConfigureAwait(false);

    /// <summary>Returns the text of the first <c>fatal:</c> line without a password that an address in it can have, or <see langword="null"/>.</summary>
    public static string? Reason(string error)
    {
        const string fatal = "fatal: ";
        return error.Split('\n').FirstOrDefault(static line => line.StartsWith(fatal, StringComparison.Ordinal)) is { } line
            ? GitSetting.Shown(line[fatal.Length..])
            : null;
    }

    private static string? Find()
    {
        const string nixOS = "/run/current-system/sw/bin/git";
        return OperatingSystem.IsWindows() ? PathExecutableResolver.Default.Find("git")
            : OperatingSystem.IsLinux() && File.Exists(nixOS) ? nixOS
            : "/usr/bin/git";
    }

    private async Task<(int ExitCode, string Output, string Error)> Config(
        string? file, ReadOnlyMemory<byte> text, string[] arguments, CancellationToken cancellationToken)
    {
        string[] source = file is null ? ["--file", "-", "--null", "--no-includes"] : ["--file", file, "--null"];
        return await Run(Start(["config", .. source, .. arguments]), text, file ?? "the configuration", cancellationToken).ConfigureAwait(false);
    }

    private ProcessStartInfo Start(string[] arguments)
    {
        ProcessStartInfo start = new(Executable ?? throw new InvalidOperationException("Git is needed to read the Git configuration, and it is not installed."), arguments)
        {
            CreateNoWindow = true,
            WorkingDirectory = Path.GetPathRoot(Home)!,
        };
        start.Environment.Clear();
        start.Environment["HOME"] = Home;
        start.Environment["LC_ALL"] = "C";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";

        // WHY: Git reads the global configuration also for a question about another file, and an error there would look like one of that file.
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";

        // WHY: Git would otherwise look for a repository around the working directory, and read its configuration.
        start.Environment["GIT_DIR"] = Path.Join(Home, ".no-git-repository");
        if (OperatingSystem.IsWindows())
        {
            start.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        }
        else
        {
            start.Environment["PATH"] = "/usr/bin:/bin";
        }

        return start;
    }

    private async Task<(int ExitCode, string Output, string Error)> Run(
        ProcessStartInfo start, ReadOnlyMemory<byte> input, string subject, CancellationToken cancellationToken)
    {
        var most = (128 * 1024) + (8 * input.Length);
        try
        {
            var result = await new BoundedProcessRunner(Limit).Capture(start, input, most, 64 * 1024, cancellationToken).ConfigureAwait(false);
            return (result.ExitCode, Encoding.UTF8.GetString(result.StandardOutput.Span), result.StandardError);
        }
        catch (InvalidOperationException exception) when (exception.InnerException is not Win32Exception)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Git printed more than {most} bytes about {subject}. Reduce the settings of that file."), exception);
        }
    }
}
