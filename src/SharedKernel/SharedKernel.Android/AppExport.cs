using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>Reads the export that an app of a phone wrote, such as a settings backup, in a form that is equal for equal content.</summary>
public static class AppExport
{
    private const int MaxBytes = 16 * 1024 * 1024;

    /// <summary>Reads the newest export of a capture.</summary>
    /// <param name="home">The directory that the directory of the capture is relative to.</param>
    /// <param name="capture">The directory, the file names and the members to leave out.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The normalized export, which the caller disposes, or <see langword="null"/> when no file matches.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The newest file is a symbolic link, is larger than 16 MiB, was written in the future, has a name that is not portable, or is not a JSON object.
    /// </exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<CapturedExport?> ReadLatest(string home, CaptureSettings capture, CancellationToken cancellationToken) =>
        await ReadLatest(home, capture, TimeProvider.System, cancellationToken).ConfigureAwait(false);

    /// <summary>Reads the newest export like the other overload, with a clock.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The newest file is refused.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    internal static async Task<CapturedExport?> ReadLatest(string home, CaptureSettings capture, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(capture);
        var directory = RepositoryPath.Parse(capture.Directory).ResolveUnder(home);
        var newest = Directory.Exists(directory)
            ? new DirectoryInfo(directory).EnumerateFiles(capture.Pattern)
                .OrderByDescending(static file => file.LastWriteTimeUtc)
                .ThenBy(static file => file.Name, StringComparer.Ordinal)
                .FirstOrDefault()
            : null;
        if (newest is null)
        {
            return null;
        }

        // WHY: A file from the future would stay the newest one and hide every later export.
        if (newest.LastWriteTimeUtc > time.GetUtcNow().UtcDateTime)
        {
            throw new InvalidOperationException("The newest export was written in the future. Correct its time or delete it.");
        }

        if (!RepositoryPath.TryParse(newest.Name, out var name))
        {
            throw new InvalidOperationException("The name of the newest export holds a character that is not portable, such as ':' or '\\'. Rename the file.");
        }

        var content = await BoundedReader.ReadFile(name.ResolveUnder(directory), MaxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The newest export is larger than 16 MiB.");
        try
        {
            return new CapturedExport(Normalize(content, capture.OmitMembers ?? []), newest);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    /// <summary>Sorts the members of every object and leaves out members of the root object.</summary>
    /// <param name="export">The export as UTF-8 JSON.</param>
    /// <param name="omittedMembers">The names of the members to leave out.</param>
    /// <returns>The normalized export as UTF-8 JSON.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="omittedMembers"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The export is not a JSON object, or repeats a member name.</exception>
    internal static byte[] Normalize(ReadOnlyMemory<byte> export, IReadOnlyCollection<string> omittedMembers)
    {
        ArgumentNullException.ThrowIfNull(omittedMembers);
        try
        {
            using var document = JsonDocument.Parse(export, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                ? StrictJson.Write(writer => WriteSorted(root, writer, omittedMembers))
                : throw new InvalidOperationException("The export must be a JSON object.");
        }
        catch (JsonException)
        {
            // WHY: The message and the position of the parser can describe the content, so they are dropped.
            throw new InvalidOperationException("The export is not valid JSON, or repeats a member name.");
        }
    }

    /// <summary>Writes a value with the members of every object in ordinal order.</summary>
    internal static void WriteSorted(JsonElement value, Utf8JsonWriter writer, IReadOnlyCollection<string> omittedMembers)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in value.EnumerateObject().Where(member => !omittedMembers.Contains(member.Name)).OrderBy(static member => member.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(member.Name);
                    WriteSorted(member.Value, writer, []);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteSorted(item, writer, []);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
