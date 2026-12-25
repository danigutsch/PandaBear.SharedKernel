using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Takes a checked-out commit to a published job image with <c>podman</c>: it takes the recipe from the commit, checks
/// every input against the recipe's <c>SHA256SUMS</c>, builds without network and without a name, runs the caller's
/// rehearsal against the image ID, pushes that ID, reads the registry's copy back by digest and compares it. Each step
/// that fails ends the publication, so nothing after it starts. It reads no credential: <c>podman</c> uses the login
/// that the operator already has.
/// </summary>
/// <param name="machine">Runs <c>git</c>, <c>podman</c> and the rehearsal program.</param>
public sealed partial class ImagePublisher(CiMachine machine)
{
    /// <summary>The placeholder that a rehearsal argument uses for the image ID.</summary>
    public const string ImagePlaceholder = "{image}";

    private const string Podman = "podman";
    private const string Containerfile = "Containerfile";
    private const string Sums = "SHA256SUMS";
    private const string SampleDigest = "@sha256:0000000000000000000000000000000000000000000000000000000000000000";
    private const UnixFileMode Readable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode Executable = Readable | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
    private static readonly string[] Status = ["--no-replace-objects", "--no-optional-locks", "status", "--porcelain=v1", "--untracked-files=all", "--ignore-submodules=none"];

    /// <summary>Checks whether <paramref name="image"/> is <c>&lt;registry&gt;/&lt;name&gt;:&lt;tag&gt;</c> without a digest.</summary>
    public static bool IsTaggedImage(string image) => image is not null && WorkflowPins.IsLiteralImage(image + SampleDigest);

    /// <summary>Checks whether <paramref name="commit"/> is a full commit ID in lowercase hexadecimal digits.</summary>
    public static bool IsCommit(string commit) => commit is not null && FullCommit().IsMatch(commit);

    /// <summary>
    /// Checks whether <paramref name="source"/> is an absolute https address without user information, query and
    /// fragment. The address becomes a label of a published image, so it must not carry a credential.
    /// </summary>
    public static bool IsSource(Uri source) =>
        source is { IsAbsoluteUri: true } && source.Scheme == Uri.UriSchemeHttps && source.UserInfo.Length == 0 && source.Query.Length == 0 && source.Fragment.Length == 0;

    /// <summary>Builds, rehearses and pushes the image, and writes <c>&lt;image&gt;@sha256:&lt;digest&gt;</c> to <paramref name="output"/> when the registry serves it.</summary>
    /// <param name="request">The checkout, the commit, the recipe, the inputs, the image and the rehearsal.</param>
    /// <param name="output">Receives the published reference as its only line.</param>
    /// <param name="progress">Receives the output of the build, the rehearsal, the push and the pull.</param>
    /// <param name="ct">Cancels the publication.</param>
    /// <exception cref="ArgumentException">The image, the commit, the recipe or the rehearsal of <paramref name="request"/> is not what its parameter documents.</exception>
    /// <exception cref="InvalidOperationException">
    /// The work tree has changes, the commit is not checked out, the recipe or an input is not what <c>SHA256SUMS</c>
    /// proves, a step failed, or the registry serves another image than the rehearsed one.
    /// </exception>
    public async Task Publish(ImagePublishRequest request, TextWriter output, TextWriter progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(progress);
        if ((request.Source is not null && !IsSource(request.Source)) || !IsTaggedImage(request.Image) || !IsCommit(request.Commit) || !RepositoryPath.IsValid(request.Recipe) || request.Recipe[0] == '-'
            || request.Rehearsal.Count == 0 || !request.Rehearsal.Skip(1).Any(static argument => argument.Contains(ImagePlaceholder, StringComparison.Ordinal)))
        {
            throw new ArgumentException("The request needs an image with a tag, a full commit, a recipe directory in the repository, a source without credentials, and a rehearsal that names " + ImagePlaceholder + ".", nameof(request));
        }

        var root = Path.GetFullPath(request.Root);
        var head = await machine.RunGit(["--no-replace-objects", "rev-parse", "--verify", "HEAD^{commit}"], root, ct).ConfigureAwait(false);
        if (!string.Equals(head.Trim(), request.Commit, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{request.Commit} is not the commit that is checked out. Name the full commit of HEAD.");
        }

        var status = await machine.RunGit(Status, root, ct).ConfigureAwait(false);
        if (status.Length != 0)
        {
            throw new InvalidOperationException("The work tree has changes that are not committed.");
        }

        // WHY: The directory is private to this user. It holds the build context, the image ID and the digest that the later steps trust.
        var work = Directory.CreateTempSubdirectory("ci-publish-image-");
        try
        {
            var context = await CreateContext(request, root, work.FullName, ct).ConfigureAwait(false);

            // WHY: The image gets no local name. The ID that the build wrote is what is rehearsed and pushed, so no other build can take its place.
            var idFile = Path.Join(work.FullName, "image");
            string[] source = request.Source is null ? [] : ["--label", "org.opencontainers.image.source=" + request.Source.AbsoluteUri.TrimEnd('/')];
            await machine.RunStreaming(
                Podman,
                ["build", "--network=none", "--pull=never", "--layers=false", "--timestamp=0", "--label", "org.opencontainers.image.revision=" + request.Commit, .. source, "--iidfile", idFile, context],
                root,
                progress,
                ct).ConfigureAwait(false);
            var id = await ReadReport(idFile, ct).ConfigureAwait(false) ?? throw new InvalidOperationException("podman build reported no image ID.");

            await machine.RunStreaming(
                request.Rehearsal[0],
                [.. request.Rehearsal.Skip(1).Select(argument => argument.Replace(ImagePlaceholder, id, StringComparison.Ordinal))],
                root,
                progress,
                ct).ConfigureAwait(false);

            var digestFile = Path.Join(work.FullName, "digest");
            await machine.RunStreaming(Podman, ["push", "--digestfile", digestFile, id, "docker://" + request.Image], root, progress, ct).ConfigureAwait(false);
            var digest = await ReadReport(digestFile, ct).ConfigureAwait(false) ?? throw new InvalidOperationException("podman push reported no SHA-256 manifest digest.");

            // WHY: A job names the image by this digest, so the registry must serve the rehearsed image under it before a workflow file names it.
            var served = request.Image[..request.Image.AsSpan().LastIndexOf(':')] + "@" + digest;
            await machine.RunStreaming(Podman, ["pull", served], root, progress, ct).ConfigureAwait(false);
            var pulled = await machine.Run(Podman, ["image", "inspect", "--format", "{{.Id}}", served], root, ct).ConfigureAwait(false);
            if (!string.Equals(WithoutAlgorithm(pulled.Trim()), WithoutAlgorithm(id), StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The registry serves another image at {served} than the one that was rehearsed.");
            }

            await output.WriteLineAsync($"{request.Image}@{digest}".AsMemory(), ct).ConfigureAwait(false);
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    private static string WithoutAlgorithm(string id) => id.StartsWith("sha256:", StringComparison.Ordinal) ? id[7..] : id;

    private static async Task<string?> ReadReport(string file, CancellationToken ct)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        var text = await File.ReadAllTextAsync(file, ct).ConfigureAwait(false);
        return Sha256Reference().IsMatch(text.Trim()) ? text.Trim() : null;
    }

    // Writes the recipe files of the commit and the inputs that SHA256SUMS proves into a new directory, and returns it.
    private async Task<string> CreateContext(ImagePublishRequest request, string root, string work, CancellationToken ct)
    {
        // WHY: The recipe comes from the commit itself, so a file that Git ignores or overlooks in the work tree is not built.
        // The list is read without replacement objects, and each file must be a blob with an ordinary mode.
        var prefix = request.Recipe.TrimEnd('/') + "/";
        var listing = await machine.RunGit(["--no-replace-objects", "--literal-pathspecs", "ls-tree", "-r", "-z", request.Commit, "--", prefix], root, ct).ConfigureAwait(false);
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

        var archive = Path.Join(work, "recipe.tar");
        await machine.RunGit(["--no-replace-objects", "--literal-pathspecs", "archive", "--format=tar", "--output=" + archive, request.Commit, "--", prefix], root, ct).ConfigureAwait(false);
        var context = Directory.CreateDirectory(Path.Join(work, "context")).FullName;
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
            if (line.Split("  ", 2) is not [var hash, var path] || !Sha256Hex().IsMatch(hash) || !RepositoryPath.IsValid(path))
            {
                throw new InvalidOperationException($"{Sums} has a line that is not <SHA-256>  <relative path>: {ControlCharacters.Escape(line)}");
            }

            var input = Path.Join(request.Inputs, path);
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

        return context;
    }

    [GeneratedRegex(@"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FullCommit();

    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Sha256Hex();

    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Sha256Reference();
}
