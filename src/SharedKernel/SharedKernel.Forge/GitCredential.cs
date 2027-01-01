using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Forge;

/// <summary>
/// Reads the token of a forge from the credentials of git, through
/// <see href="https://git-scm.com/docs/git-credential">git credential fill</see>. Git is only asked: nothing is stored
/// with <c>approve</c> and nothing is deleted with <c>reject</c>, and no one is prompted.
/// </summary>
public static class GitCredential
{
    /// <summary>Returns the password that git holds for <paramref name="forgejo"/>, or <see langword="null"/> when it holds none.</summary>
    /// <param name="askGit">Runs one short <c>git</c> call with the given standard input, such as <see cref="GitQuery.Run"/>.</param>
    /// <param name="root">A directory of the clone.</param>
    /// <param name="forgejo">The address of the forge.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The password, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="askGit"/> or <paramref name="forgejo"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">Git answers without a password, or with one that is empty or holds a control character. The message never holds the value.</exception>
    public static async Task<string?> Find(Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<CapturedProcessOutput>> askGit, string root, Uri forgejo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(askGit);
        ArgumentNullException.ThrowIfNull(forgejo);

        // WHY: a missing credential must fail and never ask. An empty core.askPass keeps git from starting a program that asks
        // for a password, GitStartInfo forbids the terminal prompt and tells Git Credential Manager not to interact, and so does
        // credential.interactive for a manager that reads the configuration of this git.
        var start = GitStartInfo.Create(root, ["-c", "core.askPass=", "-c", "credential.interactive=false", "credential", "fill"]);
        var answer = await askGit(start, Encoding.UTF8.GetBytes($"protocol=https\nhost={forgejo.Authority}\n\n"), ct).ConfigureAwait(false);
        if (answer.ExitCode != 0)
        {
            return null;
        }

        const string Key = "password=";
        var password = Encoding.UTF8.GetString(answer.StandardOutput.Span).Split('\n').FirstOrDefault(static line => line.StartsWith(Key, StringComparison.Ordinal))?[Key.Length..];
        return string.IsNullOrEmpty(password) || password.Any(char.IsControl)
            ? throw new InvalidDataException($"The git credential of {forgejo} holds no usable password: it is missing, empty or holds a control character. Correct what the credential helper answers, or set FORGEJO_TOKEN.")
            : password;
    }
}
