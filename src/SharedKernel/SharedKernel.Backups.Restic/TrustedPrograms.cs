using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// Finds the programs that read restored files. It never searches <c>PATH</c>: it looks in <c>/usr/bin</c>, for <c>dotnet</c> first at
/// the host of the running runtime, and for <c>zoxide</c> also where one account installs it, and accepts only a program that no other account can
/// replace.
/// </summary>
/// <param name="home">The home directory of the account.</param>
/// <param name="system">The directory of the programs of the system.</param>
[SupportedOSPlatform("linux")]
internal sealed class TrustedPrograms(string home, string system = "/usr/bin") : IExecutableResolver
{
    /// <summary>The program that reads the package sources of NuGet.</summary>
    public const string Dotnet = "dotnet";

    /// <summary>The program that keeps the directories of zoxide.</summary>
    public const string Zoxide = "zoxide";

    private const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
    private const UnixFileMode WriteByOthers = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;

    /// <inheritdoc />
    public string? Find(string command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        var installed = Path.Join(system, command);
        return command switch
        {
            // WHY: The directory of the runtime is shared/<framework>/<version> below the directory of its host.
            Dotnet => FindDotnet([Path.GetFullPath("../../../" + command, RuntimeEnvironment.GetRuntimeDirectory()), installed]),
            Zoxide => Find([installed, Path.Join(home, ".cargo/bin", command), Path.Join(home, ".local/bin", command)]),
            _ => Find([installed]),
        };
    }

    /// <summary>Returns the first of some absolute paths that is a program that only root and the account can replace, with its links resolved.</summary>
    public static string? Find(IEnumerable<string> candidates) => candidates.Select(Resolve).FirstOrDefault(static path => path is not null);

    /// <summary>Returns the first of some absolute paths that <see cref="Find(IEnumerable{string})"/> accepts and that has an SDK, whose command reads the sources.</summary>
    public static string? FindDotnet(IEnumerable<string> candidates) =>
        candidates.Select(Resolve).FirstOrDefault(static path => path is not null && Directory.Exists(Path.Join(Path.GetDirectoryName(path), "sdk")));

    private static string? Resolve(string candidate)
    {
        if (!Path.IsPathFullyQualified(candidate))
        {
            return null;
        }

        try
        {
            var path = FilePaths.ResolveLinks(candidate);
            var status = UnixFileStatus.ReadPath(path);
            if (status.Type != UnixFileType.RegularFile
                || (status.Mode & Execute) == 0
                || (status.SharedMode & WriteByOthers) != 0
                || (status.Owner != 0 && !status.IsOwnedByCurrentUser))
            {
                return null;
            }

            RestoreDestination.RequireSafeParent(Path.GetDirectoryName(path)!, home: null);
            return path;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
