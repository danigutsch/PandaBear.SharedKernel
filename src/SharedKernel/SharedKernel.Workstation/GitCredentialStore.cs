using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Asks Git for a credential and gives it one to keep, through
/// <see href="https://git-scm.com/docs/git-credential">git credential</see> and the credential helpers of the account. A password is only
/// on the standard input and output of Git, never in an argument or a variable. Git prompts no one: a missing credential is an answer.
/// </summary>
/// <param name="home">The home directory, whose Git configuration names the helpers.</param>
internal sealed class GitCredentialStore(string home)
{
    private const int MaxAnswerBytes = 64 * 1024;
    private const string PasswordKey = "password=";

    /// <summary>Gets the longest that one Git command may run.</summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets the absolute path of Git, or <see langword="null"/> when it is missing.</summary>
    public string? Executable { get; init; } = new GitProgram(home).Executable;

    /// <summary>Reports whether Git has a credential helper for an address. Without one it keeps nothing.</summary>
    public async Task<bool> HasHelper(string address, CancellationToken cancellationToken)
    {
        var (exitCode, output) = await Run(["config", "--get-urlmatch", "credential.helper", address], default, cancellationToken).ConfigureAwait(false);
        return exitCode == 0 && output.Split('\n').Any(static line => line.Trim().Length != 0);
    }

    /// <summary>Returns the password that Git has for a credential, or <see langword="null"/> when it has none.</summary>
    public async Task<string?> Find(StoredCredential credential, CancellationToken cancellationToken)
    {
        var (exitCode, output) = await Run(["credential", "fill"], Description(credential, password: null), cancellationToken).ConfigureAwait(false);
        return exitCode == 0
            ? output.Split('\n').FirstOrDefault(static line => line.StartsWith(PasswordKey, StringComparison.Ordinal))?[PasswordKey.Length..]
            : null;
    }

    /// <summary>Gives Git a credential to keep. Whether a helper kept it, only <see cref="Find"/> tells.</summary>
    /// <exception cref="InvalidOperationException">Git failed.</exception>
    public async Task Keep(StoredCredential credential, string password, CancellationToken cancellationToken)
    {
        var description = Description(credential, password);
        try
        {
            var (exitCode, _) = await Run(["credential", "approve"], description, cancellationToken).ConfigureAwait(false);
            if (exitCode != 0)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"git credential approve failed with exit code {exitCode} for {credential.Address}."));
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(description);
        }
    }

    private static byte[] Description(StoredCredential credential, string? password)
    {
        var host = new Uri(credential.Address).Authority;
        return Encoding.UTF8.GetBytes($"protocol=https\nhost={host}\nusername={credential.UserName}\n{(password is null ? string.Empty : PasswordKey + password + "\n")}\n");
    }

    private async Task<(int ExitCode, string Output)> Run(string[] arguments, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        // WHY: an empty core.askPass keeps Git from starting a program that asks, and the interactive setting and variable tell Git
        // Credential Manager to fail where it would open a prompt. GitStartInfo forbids the terminal prompt.
        ProcessStartInfo start = new(
            Executable ?? throw new InvalidOperationException("Git is needed to keep a credential, and it is not installed."),
            ["-c", "core.askPass=", "-c", "credential.interactive=false", .. arguments])
        {
            CreateNoWindow = true,
            WorkingDirectory = Path.GetPathRoot(home)!,
        };
        GitStartInfo.ApplyEnvironment(start);
        start.Environment["HOME"] = home;
        start.Environment["LC_ALL"] = "C";
        start.Environment["GCM_INTERACTIVE"] = "0";

        // WHY: Git would otherwise look for a repository around the working directory, and read the helpers of its configuration.
        start.Environment["GIT_DIR"] = Path.Join(home, ".no-git-repository");
        var result = await new BoundedProcessRunner(Limit).Capture(start, input, MaxAnswerBytes, MaxAnswerBytes, cancellationToken).ConfigureAwait(false);
        return (result.ExitCode, Encoding.UTF8.GetString(result.StandardOutput.Span));
    }
}
