using System.Buffers;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// The file with the managed credential helper. It is refused when Git could not start the helper, because Git would then ask for a password
/// instead of saying why.
/// </summary>
/// <param name="git">Reads the source.</param>
/// <param name="credentials">The addresses and the file of each that may name a helper for it.</param>
/// <param name="declaration">The files and links that the step installs, which can be missing yet.</param>
internal sealed class GitCredentialKind(GitProgram git, IReadOnlyList<GitCredentialDeclaration> credentials, HomeFilesDeclaration declaration) : IHomeFileKind
{
    private const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private const string NotExecutable = "whose program is a file that is not executable.";

    /// <summary>What a shell or Git would not take as a part of a plain path.</summary>
    private static readonly SearchValues<char> Syntax = SearchValues.Create("\t\\\"'`$*?[;&|<>(){}");

    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var credential = credentials.First(credential => credential.Helper == context.File.Target);
        var entries = await git.List(context.Source, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Git cannot read the source {context.File.Source}.");
        var helpers = entries.Select(static entry => entry.Split('\n', 2)).ToArray();
        if (helpers.Length == 0 || helpers.Any(helper => helper[0] != credential.Key || helper.Length != 2))
        {
            throw new InvalidOperationException($"The source {context.File.Source} must set only {credential.Key}, with a value.");
        }

        foreach (var value in helpers.Select(static helper => helper[1]).Where(static value => value.Length != 0))
        {
            if (Problem(value, context.Home) is { } problem)
            {
                // WHY: A helper can be a command with a secret, so the message only names the file.
                throw new InvalidOperationException($"The source {context.File.Source} names a helper {problem}");
            }
        }

        return context.Source;
    }

    /// <summary>Returns why Git could not start a helper, without any part of it, or <see langword="null"/>.</summary>
    private string? Problem(string helper, string home)
    {
        var isShell = helper[0] == '!';
        var program = Program(isShell ? helper[1..] : helper);
        var relative = isShell && program.StartsWith("~/", StringComparison.Ordinal) ? program[2..] : null;
        if ((relative is null && !Path.IsPathFullyQualified(program)) || program.AsSpan().ContainsAny(Syntax) || (relative is not null && !RepositoryPath.IsValid(relative)))
        {
            return "that must start with the plain absolute path of its program, or with !~/ and a path below the home directory. Only a space may follow a backslash.";
        }

        // WHY: A link that the step creates starts only what it leads to, so that is what must exist.
        var file = BehindLinks(Path.GetFullPath(relative is null ? program : Path.Join(home, relative)), home);
        if (declaration.Files.FirstOrDefault(installed => Path.GetFullPath(Path.Join(home, installed.Target)) == file) is { } declared)
        {
            // WHY: The step installs the file without the right to run it then. Windows has no such right.
            return declared.Executable || OperatingSystem.IsWindows() ? null : NotExecutable;
        }

        if (!File.Exists(file))
        {
            return "whose program is a file that is missing.";
        }

        return !OperatingSystem.IsWindows() && (File.GetUnixFileMode(File.ResolveLinkTarget(file, returnFinalTarget: true)?.FullName ?? file) & Execute) == 0
            ? NotExecutable
            : null;
    }

    /// <summary>Returns what a path leads to once the declared links exist. Links that lead to each other end at one of them.</summary>
    private string BehindLinks(string path, string home)
    {
        // WHY: The step creates no link on Windows, and refuses the declaration when it comes to one.
        if (OperatingSystem.IsWindows())
        {
            return path;
        }

        var links = declaration.InstalledLinks.ToDictionary(link => Path.GetFullPath(Path.Join(home, link.Target)), static link => link.Text, StringComparer.Ordinal);
        for (var followed = 0; followed < links.Count && links.TryGetValue(path, out var text); followed++)
        {
            path = Path.GetFullPath(text, Path.GetDirectoryName(path)!);
        }

        return path;
    }

    /// <summary>
    /// Returns the path that starts a helper, up to its first space. A space after a backslash belongs to the path, as the shell reads it
    /// that starts the helper for Git. Any other backslash stays, and is refused as syntax.
    /// </summary>
    private static string Program(string command)
    {
        StringBuilder program = new();
        var index = 0;
        while (index < command.Length && command[index] != ' ')
        {
            var isEscapedSpace = command[index] == '\\' && index + 1 < command.Length && command[index + 1] == ' ';
            program.Append(isEscapedSpace ? ' ' : command[index]);
            index += isEscapedSpace ? 2 : 1;
        }

        return program.ToString();
    }
}
