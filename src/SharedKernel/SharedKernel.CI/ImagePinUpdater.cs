using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.IO;
using SharedKernel.InputNormalization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace SharedKernel.CI;

/// <summary>
/// Moves a job image to another tag and digest in every workflow and action file that <see cref="WorkflowPins.Verify"/>
/// reads. It replaces text, so comments, layout, line endings and a byte order mark stay; the tag and the digest of a
/// reference change together. It sends no request: the caller supplies the digest.
/// </summary>
/// <param name="machine">Runs <c>git status</c>, which says whether a file has changes that are not committed.</param>
public sealed class ImagePinUpdater(CiMachine machine)
{
    private const string Sample = "registry.example/name";
    private const string SampleTag = "tag";
    private const string SampleDigest = "sha256:0000000000000000000000000000000000000000000000000000000000000000";
    private const int MaxFileBytes = 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly string[] Status = ["--literal-pathspecs", "--no-optional-locks", "status", "--porcelain=v1", "--untracked-files=all", "--ignored=matching", "--ignore-submodules=none", "-z", "--"];

    /// <summary>Checks whether <paramref name="image"/> is <c>&lt;registry&gt;/&lt;name&gt;</c> as a job image names it, without tag and digest.</summary>
    public static bool IsImage(string image) => image is not null && WorkflowPins.IsLiteralImage($"{image}:{SampleTag}@{SampleDigest}");

    /// <summary>Checks whether <paramref name="tag"/> is an image tag.</summary>
    public static bool IsTag(string tag) => tag is not null && WorkflowPins.IsLiteralImage($"{Sample}:{tag}@{SampleDigest}");

    /// <summary>Checks whether <paramref name="digest"/> is <c>sha256:</c> and 64 lowercase hexadecimal digits.</summary>
    public static bool IsDigest(string digest) => digest is not null && WorkflowPins.IsLiteralImage($"{Sample}:{SampleTag}@{digest}");

    /// <summary>
    /// Lists every reference of the image that names another tag or digest, one line <c>&lt;path&gt;:&lt;line&gt;: &lt;reference&gt;</c>
    /// each, and writes the files when <see cref="ImagePinRequest.Force"/> is set.
    /// </summary>
    /// <param name="request">The checkout, the image, and the tag and digest to write.</param>
    /// <param name="output">Receives the list and the closing line.</param>
    /// <param name="ct">Cancels the update.</param>
    /// <exception cref="ArgumentException">The image, the tag or the digest of <paramref name="request"/> is not one.</exception>
    /// <exception cref="InvalidOperationException">
    /// No file names the image with a tag and a SHA-256 digest; a file that would change is not the content that HEAD
    /// holds; a reference is written with an escape or over several lines; a workflow or action file is a link, larger
    /// than 1 MiB or not UTF-8; the root has no workflow file; or Git failed.
    /// </exception>
    public async Task Update(ImagePinRequest request, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        if (!IsImage(request.Image) || !IsTag(request.Tag) || !IsDigest(request.Digest))
        {
            throw new ArgumentException("The image, the tag and the digest must form " + WorkflowPins.ImageForm + ".", nameof(request));
        }

        var root = Path.GetFullPath(request.Root);
        var reference = $"{request.Image}:{request.Tag}@{request.Digest}";

        // WHY: The image must start the reference, so a mirror path that ends in the same name is another image.
        var pattern = new Regex(
            @"(?:(?<=docker://)|(?<![A-Za-z0-9._/:@-]))" + Regex.Escape(request.Image) + @":[A-Za-z0-9_][A-Za-z0-9._-]{0,127}@sha256:[0-9a-f]{64}(?![0-9A-Za-z])",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(5));
        List<(string File, byte[] Content)> changes = [];
        List<string> lines = [];
        var current = 0;
        foreach (var file in Files(root, request.Workflows))
        {
            var relative = ControlCharacters.Escape(WorkflowPins.Relative(root, file));
            var text = await ReadText(file, relative, ct).ConfigureAwait(false);
            var before = lines.Count;
            var updated = pattern.Replace(text, match =>
            {
                if (string.Equals(match.Value, reference, StringComparison.Ordinal))
                {
                    current++;
                    return reference;
                }

                lines.Add($"{relative}:{text.AsSpan(0, match.Index).Count('\n') + 1}: {match.Value}");
                return reference;
            });
            // WHY: YAML can write a reference with an escape or over several lines. The text search misses that form, and
            // the pin check would still accept the old reference, so the update would end half done without a sign.
            if (Unreached(updated, pattern, reference) is { } line)
            {
                throw new InvalidOperationException(
                    $"{relative}:{line}: A reference of {request.Image} is written with an escape or over several lines, so it cannot be replaced. Write it on one line without escapes.");
            }

            if (lines.Count == before)
            {
                continue;
            }

            if (!await IsCommitted(root, WorkflowPins.Relative(root, file), ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"{relative} has changes that are not committed. Commit or discard them first.");
            }

            changes.Add((file, Utf8.GetBytes(updated)));
        }

        await Finish(request, reference, lines, changes, current, output, ct).ConfigureAwait(false);
    }

    private static List<string> Files(string root, string? directory)
    {
        List<WorkflowPinProblem> linked = [];
        var (workflows, actions) = WorkflowPins.Files(root, directory, linked);
        if (linked.Count != 0)
        {
            throw new InvalidOperationException(string.Join('\n', linked));
        }

        return [.. workflows, .. actions];
    }

    private static async Task<string> ReadText(string file, string relative, CancellationToken ct)
    {
        var info = new FileInfo(file);
        if (info.LinkTarget is not null || info.Length > MaxFileBytes)
        {
            throw new InvalidOperationException($"{relative} is a link or larger than 1 MiB, so it cannot be updated.");
        }

        try
        {
            return Utf8.GetString(await BoundedReader.ReadAllBytes(file, BoundedReader.TextFileLimit, ct).ConfigureAwait(false));
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidOperationException($"{relative} is not UTF-8, so it cannot be updated.");
        }
    }

    // Prints the references that change, then previews or writes the files.
    private static async Task Finish(ImagePinRequest request, string reference, List<string> lines, List<(string File, byte[] Content)> changes, int current, TextWriter output, CancellationToken ct)
    {
        if (lines.Count == 0)
        {
            if (current == 0)
            {
                throw new InvalidOperationException($"No workflow file names {request.Image} with a tag and a SHA-256 digest.");
            }

            await output.WriteLineAsync($"Nothing to change: {Count(current, "reference")} already {(current == 1 ? "names" : "name")} {reference}.".AsMemory(), ct).ConfigureAwait(false);
            return;
        }

        foreach (var line in lines)
        {
            await output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }

        var summary = $"{Count(lines.Count, "reference")} in {Count(changes.Count, "file")}";
        if (!request.Force)
        {
            await output.WriteLineAsync($"Preview: {summary} would name {reference}. Pass --force to write them.".AsMemory(), ct).ConfigureAwait(false);
            return;
        }

        foreach (var (file, content) in changes)
        {
            await File.WriteAllBytesAsync(file, content, ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync($"Wrote {summary}: they name {reference}.".AsMemory(), ct).ConfigureAwait(false);
    }

    // WHY: git status reports nothing for a file it is told to overlook, for a file of a submodule and for a nested
    // repository, so the file must also be the very content that HEAD holds at its path.
    private async Task<bool> IsCommitted(string root, string relative, CancellationToken ct)
    {
        var status = await machine.RunGit([.. Status, relative], root, ct).ConfigureAwait(false);
        if (status.Length != 0)
        {
            return false;
        }

        try
        {
            var committed = await machine.RunGit(["rev-parse", "--verify", "--end-of-options", "HEAD:./" + relative], root, ct).ConfigureAwait(false);
            var present = await machine.RunGit(["hash-object", "--", relative], root, ct).ConfigureAwait(false);
            return string.Equals(committed.Trim(), present.Trim(), StringComparison.Ordinal);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    // Returns the line of the first scalar whose value holds a reference of the image other than the new one. It reads
    // the scalar events of the text, where an alias is one event, so anchors and aliases cannot multiply the work.
    private static long? Unreached(string text, Regex pattern, string reference)
    {
        using var reader = new StringReader(text);
        var parser = new Parser(reader);
        try
        {
            while (parser.MoveNext())
            {
                if (parser.Current is Scalar scalar && pattern.Matches(scalar.Value).Any(match => !string.Equals(match.Value, reference, StringComparison.Ordinal)))
                {
                    return scalar.Start.Line;
                }
            }
        }
        catch (YamlException)
        {
            // WHY: No runner starts a file that is not YAML, and the pin check refuses it, so it holds no reference to reach.
            return null;
        }

        return null;
    }

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
