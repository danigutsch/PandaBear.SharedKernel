using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Replaces the written value of image references in the text of a file, and publishes the result without touching anything else: comments, order and line endings stay.</summary>
internal static class ImageRewrite
{
    /// <summary>Returns the text with each reference rewritten to carry its digest.</summary>
    internal static string Apply(string text, IEnumerable<(ImageReference Reference, string Digest)> edits)
    {
        var builder = new StringBuilder(text);
        foreach (var (reference, digest) in edits.OrderByDescending(static edit => edit.Reference.Start))
        {
            builder.Remove(reference.Start, reference.End - reference.Start).Insert(reference.Start, reference.Pinned(digest));
        }

        return builder.ToString();
    }

    /// <summary>Publishes new text for a file, keeping its permissions, after proving that the file still holds the text that the edits were made against.</summary>
    /// <exception cref="IOException">The file changed since it was read, or cannot be written.</exception>
    internal static async Task Publish(string directory, ImageFile file, string text, CancellationToken ct)
    {
        if (await EndpointFiles.ReadText(directory, file.Path, ct).ConfigureAwait(false) != file.Text)
        {
            throw new IOException("The file changed while the tool ran.");
        }

        var full = RepositoryPath.Parse(file.Path).ResolveUnder(directory);
        try
        {
            UnixFileMode? mode = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(full);
            AtomicFile.Replace(full, new UTF8Encoding(false).GetBytes(text));
            if (mode is { } kept && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(full, kept);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("The file cannot be written.", ex);
        }
    }
}
