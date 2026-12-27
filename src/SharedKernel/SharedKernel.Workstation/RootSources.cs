using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Keeps the files that root installs apart from the files that a section writes below the home directory.</summary>
internal static class RootSources
{
    /// <summary>
    /// Checks that <c>homeFiles</c>, <c>privateFiles</c>, <c>sshClient</c>, and <c>authorizedKeys</c> write no file that root installs and no
    /// directory of one, because nothing checks who can change what they write.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <param name="root">The root of the repository.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="section">The section whose files root installs.</param>
    /// <param name="sources">The files, as paths below the root.</param>
    /// <exception cref="InvalidOperationException">One of them writes such a file.</exception>
    public static void Require(WorkstationConfiguration configuration, string root, string home, string section, IEnumerable<string> sources)
    {
        // WHY: Without a home directory these sections write nothing.
        if (!Path.IsPathFullyQualified(home))
        {
            return;
        }

        var written = WrittenBelowHome(configuration);
        foreach (var source in sources)
        {
            string[] paths = [.. Prefixes(source).Select(path => Path.Join(root, path))];
            if (written.FirstOrDefault(entry => paths.Any(path => FilePaths.MayNameSameFile(Path.Join(home, entry.Target), path))).Section is { } writer)
            {
                throw new InvalidOperationException($"{writer} writes {source}, which is a source of {section}. Root installs only what the repository itself holds.");
            }
        }
    }

    /// <summary>Returns each file and directory below the home directory that a section writes, with the name of the section.</summary>
    private static (string Section, string Target)[] WrittenBelowHome(WorkstationConfiguration configuration)
    {
        var privateFiles = configuration.PrivateFiles;
        var sshClient = configuration.SshClient;
        var authorizedKeys = configuration.AuthorizedKeys;
        return
        [
            .. (configuration.HomeFiles?.Targets ?? []).Select(static target => ("homeFiles", target)),
            .. privateFiles is null ? [] : privateFiles.Targets.Append(privateFiles.Receipt).Select(static target => ("privateFiles", target)),
            .. sshClient is null ? [] : new[] { sshClient.Fragment, sshClient.KnownHosts, "config" }.Select(static name => ("sshClient", $".ssh/{name}")),
            .. authorizedKeys is null ? [] : new[] { AuthorizedKeysText.FileName, authorizedKeys.Recovery }.Select(static name => ("authorizedKeys", $".ssh/{name}")),
        ];
    }

    /// <summary>Returns each directory of a relative path, and the path itself.</summary>
    private static IEnumerable<string> Prefixes(string path) =>
        path.Select(static (character, index) => (character, index)).Where(static pair => pair.character == '/').Select(pair => path[..pair.index]).Append(path);
}
