using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Takes a checked-out commit to a published job image with <c>podman</c>: it takes the recipe from the commit, checks
/// every input against the recipe's <c>SHA256SUMS</c>, builds without network and without a name, runs the caller's
/// rehearsal against the image ID, pushes that ID, reads the registry's copy back by digest and compares it. Each step
/// that fails ends the publication, so nothing after it starts. Without a login in the request it reads no credential:
/// <c>podman</c> uses the login that the operator already has. With one, the push and the read back get a file that
/// only this user can read, in the private directory of the publication; it names the login for the repository of the
/// image and nothing else, and it is removed when the read back ends or a step fails.
/// </summary>
/// <param name="machine">Runs <c>git</c>, <c>podman</c> and the rehearsal program.</param>
public sealed partial class ImagePublisher(CiMachine machine)
{
    /// <summary>The placeholder that a rehearsal argument uses for the image ID.</summary>
    public const string ImagePlaceholder = "{image}";

    private const string Podman = "podman";
    private const string SampleDigest = "@sha256:0000000000000000000000000000000000000000000000000000000000000000";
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
            var context = await new ImageBuildContext(machine).Create(request, root, work.FullName, ct).ConfigureAwait(false);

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

            var digest = await PushAndReadBack(request, id, root, work.FullName, progress, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"{request.Image}@{digest}".AsMemory(), ct).ConfigureAwait(false);
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    private async Task<string> PushAndReadBack(ImagePublishRequest request, string id, string root, string work, TextWriter progress, CancellationToken ct)
    {
        // WHY: The file exists only from here to the read back, so the build and the rehearsal run while no copy of the password is on disk.
        var repository = request.Image[..request.Image.AsSpan().LastIndexOf(':')];
        string[] login = request.Login is null ? [] : ["--authfile", await WriteLogin(request.Login, repository, work, ct).ConfigureAwait(false)];
        string digest;
        try
        {
            var digestFile = Path.Join(work, "digest");
            await machine.RunStreaming(Podman, ["push", "--digestfile", digestFile, .. login, id, "docker://" + request.Image], root, progress, ct).ConfigureAwait(false);
            digest = await ReadReport(digestFile, ct).ConfigureAwait(false) ?? throw new InvalidOperationException("podman push reported no SHA-256 manifest digest.");

            // WHY: A job names the image by this digest, so the registry must serve the rehearsed image under it before a workflow file names it.
            await machine.RunStreaming(Podman, ["pull", .. login, repository + "@" + digest], root, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            if (login.Length != 0)
            {
                File.Delete(login[1]);
            }
        }

        var served = repository + "@" + digest;
        var pulled = await machine.Run(Podman, ["image", "inspect", "--format", "{{.Id}}", served], root, ct).ConfigureAwait(false);
        return string.Equals(WithoutAlgorithm(pulled.Trim()), WithoutAlgorithm(id), StringComparison.Ordinal)
            ? digest
            : throw new InvalidOperationException($"The registry serves another image at {served} than the one that was rehearsed.");
    }

    // WHY: podman login would write the same file, and it takes the password only on standard input, which the process runner does not offer.
    private static async Task<string> WriteLogin(ImageRegistryLogin login, string repository, string directory, CancellationToken ct)
    {
        var file = Path.Join(directory, "auth.json");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var stream = new FileStream(file, options);
        await using (stream.ConfigureAwait(false))
        {
            var writer = new Utf8JsonWriter(stream);
            await using (writer.ConfigureAwait(false))
            {
                writer.WriteStartObject();
                writer.WriteStartObject("auths");
                writer.WriteStartObject(repository);
                writer.WriteBase64String("auth", Encoding.UTF8.GetBytes(login.User + ":" + login.Password));
                writer.WriteEndObject();
                writer.WriteEndObject();
                writer.WriteEndObject();
                await writer.FlushAsync(ct).ConfigureAwait(false);
            }
        }

        return file;
    }

    private static string WithoutAlgorithm(string id) => id.StartsWith("sha256:", StringComparison.Ordinal) ? id[7..] : id;

    private static async Task<string?> ReadReport(string file, CancellationToken ct)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        var text = await BoundedReader.ReadAllText(file, BoundedReader.TextFileLimit, ct).ConfigureAwait(false);
        return Sha256Reference().IsMatch(text.Trim()) ? text.Trim() : null;
    }

    [GeneratedRegex(@"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FullCommit();

    [GeneratedRegex(@"\Asha256:[0-9a-f]{64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Sha256Reference();
}
