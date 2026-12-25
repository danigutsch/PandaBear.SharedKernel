using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Writes the build context of a job image: the recipe files as the commit holds them, and the inputs that the recipe's
/// <c>SHA256SUMS</c> proves.
/// </summary>
/// <param name="machine">Runs <c>git</c>.</param>
internal sealed partial class ImageBuildContext(CiMachine machine)
{
    private const string Containerfile = "Containerfile";
    private const string Sums = "SHA256SUMS";
    private const UnixFileMode Readable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode Executable = Readable | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>Writes the recipe files of the commit and the inputs that <c>SHA256SUMS</c> proves into a new directory under <paramref name="work"/>, and returns it.</summary>
    /// <param name="request">The commit, the recipe and the inputs directory.</param>
    /// <param name="root">The absolute root of the checkout.</param>
    /// <param name="work">A directory that is private to this run.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <exception cref="InvalidOperationException">The recipe or an input is not what the commit and <c>SHA256SUMS</c> prove.</exception>
    public async Task<string> Create(ImagePublishRequest request, string root, string work, CancellationToken ct)
    {
        var prefix = request.Recipe.TrimEnd('/') + "/";
        var committed = await ListRecipe(request.Commit, prefix, root, ct).ConfigureAwait(false);

        // WHY: Line-ending conversion is a setting of the machine, so it is turned off; a conversion that an attribute of
        // the repository asks for is refused below.
        var archive = Path.Join(work, "recipe.tar");
        await machine.RunGit(["--no-replace-objects", "--literal-pathspecs", "-c", "core.autocrlf=false", "archive", "--format=tar", "--output=" + archive, request.Commit, "--", prefix], root, ct).ConfigureAwait(false);
        var context = Directory.CreateDirectory(Path.Join(work, "context")).FullName;
        var extracted = await Extract(archive, context, prefix, committed, ct).ConfigureAwait(false);

        // WHY: git archive applies filters, line-ending conversion and export attributes of the repository. Each file is
        // therefore hashed as Git hashes a blob and compared with the commit, and no file of the commit may be missing.
        var hashes = await machine.RunGit(["--no-replace-objects", "hash-object", "--no-filters", "--", .. extracted.Select(name => Path.Join(context, name))], root, ct).ConfigureAwait(false);
        var blobs = hashes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var different = blobs.Length != extracted.Count
            ? committed.Keys.First()
            : committed.Keys.Except(extracted, StringComparer.Ordinal).FirstOrDefault() ?? extracted.Where((name, index) => !string.Equals(blobs[index], committed[name].Id, StringComparison.Ordinal)).FirstOrDefault();
        if (different is not null)
        {
            throw new InvalidOperationException($"{ControlCharacters.Escape(prefix + different)} in the build context is not the content that the commit holds.");
        }

        if (!OperatingSystem.IsWindows())
        {
            foreach (var name in extracted)
            {
                File.SetUnixFileMode(Path.Join(context, name), committed[name].Mode);
            }
        }

        foreach (var line in await File.ReadAllLinesAsync(Path.Join(context, Sums), ct).ConfigureAwait(false))
        {
            await AddInput(request.Inputs, context, line, ct).ConfigureAwait(false);
        }

        return context;
    }

    // WHY: The recipe comes from the commit itself, so a file that Git ignores or overlooks in the work tree is not built.
    // The list is read without replacement objects, and each file must be a blob with an ordinary mode.
    private async Task<Dictionary<string, (string Id, UnixFileMode Mode)>> ListRecipe(string commit, string prefix, string root, CancellationToken ct)
    {
        var listing = await machine.RunGit(["--no-replace-objects", "--literal-pathspecs", "ls-tree", "-r", "-z", commit, "--", prefix], root, ct).ConfigureAwait(false);
        Dictionary<string, (string Id, UnixFileMode Mode)> committed = new(StringComparer.Ordinal);
        foreach (var entry in listing.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (entry.Split('\t', 2) is not [var description, var path] || description.Split(' ') is not [var mode, var type, var id] || !path.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("git ls-tree listed the recipe in a form that cannot be read.");
            }

            if (type != "blob" || mode is not ("100644" or "100755") || !RepositoryPath.IsValid(path))
            {
                throw new InvalidOperationException($"{ControlCharacters.Escape(path)} in the recipe is not a regular file, so the recipe cannot be built.");
            }

            committed.Add(path[prefix.Length..], (id, mode == "100755" ? Executable : Readable));
        }

        if (!committed.ContainsKey(Containerfile) || !committed.ContainsKey(Sums))
        {
            throw new InvalidOperationException($"The commit has no {prefix}{Containerfile} or no {prefix}{Sums}.");
        }

        return committed;
    }

    private static async Task<List<string>> Extract(string archive, string context, string prefix, Dictionary<string, (string Id, UnixFileMode Mode)> committed, CancellationToken ct)
    {
        List<string> extracted = [];
        var stream = File.OpenRead(archive);
        await using (stream.ConfigureAwait(false))
        {
            var reader = new TarReader(stream);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false) is { } entry)
                {
                    var name = entry.Name.TrimEnd('/');
                    if (entry.EntryType is TarEntryType.Directory or TarEntryType.GlobalExtendedAttributes or TarEntryType.ExtendedAttributes)
                    {
                        continue;
                    }

                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !name.StartsWith(prefix, StringComparison.Ordinal) || !committed.ContainsKey(name[prefix.Length..]))
                    {
                        throw new InvalidOperationException($"{ControlCharacters.Escape(name)} in the recipe is not a regular file, so the recipe cannot be built.");
                    }

                    var file = Path.Join(context, name[prefix.Length..]);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await entry.ExtractToFileAsync(file, overwrite: false, ct).ConfigureAwait(false);
                    extracted.Add(name[prefix.Length..]);
                }
            }
        }

        return extracted;
    }

    // Copies the input that one line of SHA256SUMS names into the context and proves the copy against the line.
    private static async Task AddInput(string inputs, string context, string line, CancellationToken ct)
    {
        if (line.Split("  ", 2) is not [var hash, var path] || !Sha256Hex().IsMatch(hash) || !RepositoryPath.IsValid(path))
        {
            throw new InvalidOperationException($"{Sums} has a line that is not <SHA-256>  <relative path>: {ControlCharacters.Escape(line)}");
        }

        var input = Path.Join(inputs, path);
        if (!File.Exists(input))
        {
            throw new InvalidOperationException($"{ControlCharacters.Escape(path)} is not in the inputs directory.");
        }

        var copy = Path.Join(context, path);
        try
        {
            if (File.Exists(copy) || Directory.Exists(copy))
            {
                throw new IOException();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(input, copy);
        }
        catch (IOException)
        {
            throw new InvalidOperationException($"{ControlCharacters.Escape(path)} is listed in {Sums} and is a file of the recipe or listed twice.");
        }

        // WHY: The list proves bytes only, so the mode is fixed and not taken from the operator's file.
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(copy, Readable);
        }

        // WHY: The copy is hashed, so the bytes that were checked are the bytes that are built.
        var content = File.OpenRead(copy);
        await using (content.ConfigureAwait(false))
        {
            var actual = await SHA256.HashDataAsync(content, ct).ConfigureAwait(false);
            if (!string.Equals(Convert.ToHexStringLower(actual), hash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{ControlCharacters.Escape(path)} does not match its SHA-256 in {Sums}.");
            }
        }
    }

    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Sha256Hex();
}
