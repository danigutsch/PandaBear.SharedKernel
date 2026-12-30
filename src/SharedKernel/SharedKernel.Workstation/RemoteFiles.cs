using System.Formats.Tar;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>The committed files that a remote machine gets: the profile, <c>global.json</c>, and the two scripts that install the SDK and the tools.</summary>
internal sealed class RemoteFiles
{
    private const int MaxArchiveBytes = 64 * 1024 * 1024;
    private const int MaxErrorBytes = 64 * 1024;

    private RemoteFiles(string profile, string commit, byte[] archive, IReadOnlyDictionary<string, string> hashes)
    {
        Profile = profile;
        Commit = commit;
        Archive = archive;
        Hashes = hashes;
        ArchiveHash = Convert.ToHexStringLower(SHA256.HashData(archive));
    }

    /// <summary>Gets the path of the profile relative to the repository.</summary>
    public string Profile { get; }

    /// <summary>Gets the commit that the files are from.</summary>
    public string Commit { get; }

    /// <summary>Gets the files as a tar archive.</summary>
    public byte[] Archive { get; }

    /// <summary>Gets the SHA-256 of the archive.</summary>
    public string ArchiveHash { get; }

    /// <summary>Gets the SHA-256 of each file by its path.</summary>
    public IReadOnlyDictionary<string, string> Hashes { get; }

    /// <summary>Reads the files of the current commit.</summary>
    /// <param name="root">The absolute directory of the profile, without links in its path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">
    /// The directory is not a profile below a Git repository, one of the files is missing or has changes without a commit, or the commit has an entry that is not a file.
    /// </exception>
    public static async Task<RemoteFiles> Read(string root, CancellationToken cancellationToken)
    {
        var top = await Text(root, cancellationToken, "rev-parse", "--show-toplevel").ConfigureAwait(false);
        var repository = top.TrimEnd('\r', '\n');
        var profile = Path.GetRelativePath(repository, root).Replace('\\', '/');
        if (!DeclarationRules.IsRelativePath(profile))
        {
            throw new InvalidOperationException("The root must be the directory of one machine below the root of its Git repository.");
        }

        string[] paths = ["global.json", RemoteScripts.DotnetScript, RemoteScripts.ToolsScript, profile];
        var changes = await Text(repository, cancellationToken, ["--literal-pathspecs", "status", "--porcelain", "--untracked-files=all", "--", .. paths]).ConfigureAwait(false);
        if (HostProgram.Lines(changes) is [var first, ..])
        {
            throw new InvalidOperationException($"Only committed files are sent. Commit the changes of the machine's files first: {first}");
        }

        var head = await Text(repository, cancellationToken, "rev-parse", "--verify", "HEAD^{commit}").ConfigureAwait(false);
        var commit = head.Trim();
        var tree = await Text(repository, cancellationToken, ["--literal-pathspecs", "ls-tree", "-r", "-z", "--full-tree", commit, "--", .. paths]).ConfigureAwait(false);
        (string Id, string Path)[] entries = [.. tree.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(Entry)];
        if (paths[..^1].FirstOrDefault(path => !entries.Any(entry => entry.Path == path)) is { } missing)
        {
            throw new InvalidOperationException($"The commit has no {missing}, which every machine needs.");
        }

        var (archive, hashes) = await Pack(repository, entries, cancellationToken).ConfigureAwait(false);
        return new RemoteFiles(profile, commit, archive, hashes);
    }

    /// <summary>Reads a line of <c>git ls-tree</c>: the mode, the type, and the identifier, then a tab and the path.</summary>
    private static (string Id, string Path) Entry(string line)
    {
        var parts = line.Split('\t', 2);
        return parts[0].Split(' ') is ["100644" or "100755", "blob", var id] && DeclarationRules.IsRelativePath(parts[1]) && !parts[1].Contains('\\', StringComparison.Ordinal)
            ? (id, parts[1])
            : throw new InvalidOperationException($"{parts[^1]} is not an ordinary file with a portable name, so it cannot be sent.");
    }

    /// <summary>
    /// Packs the content that the commit stores. Git prints each object as a line with the identifier, the type, and the size, then the content and a
    /// line feed. <c>git archive</c> would instead run the filters of the repository, which can decrypt a file or change its line endings, and leave out
    /// files that an attribute names.
    /// </summary>
    private static async Task<(byte[] Archive, Dictionary<string, string> Hashes)> Pack(
        string repository, (string Id, string Path)[] entries, CancellationToken cancellationToken)
    {
        var requests = Encoding.ASCII.GetBytes(string.Concat(entries.Select(static entry => entry.Id + "\n")));
        ReadOnlyMemory<byte> objects = await Git(repository, ["cat-file", "--batch"], requests, cancellationToken).ConfigureAwait(false);
        Dictionary<string, string> hashes = new(StringComparer.Ordinal);
        using MemoryStream stream = new();
        using (TarWriter writer = new(stream, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (id, path) in entries)
            {
                var end = objects.Span.IndexOf((byte)'\n');
                if (end < 0 || Encoding.ASCII.GetString(objects.Span[..end]).Split(' ') is not [var found, "blob", var size] || found != id)
                {
                    throw new InvalidOperationException($"Git did not return the content of {path}.");
                }

                var content = objects.Slice(end + 1, int.Parse(size, CultureInfo.InvariantCulture));
                objects = objects[(end + 1 + content.Length + 1)..];
                hashes[path] = Convert.ToHexStringLower(SHA256.HashData(content.Span));
                using MemoryStream data = new(content.ToArray(), writable: false);
                PaxTarEntry entry = new(TarEntryType.RegularFile, path)
                {
                    DataStream = data,
                    Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                    ModificationTime = DateTimeOffset.UnixEpoch,
                };
                await writer.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
            }
        }

        return (stream.ToArray(), hashes);
    }

    private static async Task<string> Text(string directory, CancellationToken cancellationToken, params string[] arguments)
    {
        var output = await Git(directory, arguments, default, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(output);
    }

    private static async Task<byte[]> Git(string directory, string[] arguments, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        var startInfo = GitStartInfo.Create(directory, arguments);
        var output = await new BoundedProcessRunner(GitStartInfo.Timeout)
            .Capture(startInfo, input, MaxArchiveBytes, MaxErrorBytes, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0
            ? output.StandardOutput.ToArray()
            : throw HostProgram.Failed("Reading the files from Git", new ProcessOutput(output.ExitCode, string.Empty, output.StandardError));
    }
}
