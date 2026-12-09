using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Uploads one file through the server's asset endpoint, streamed from a read-only open; the file is never modified, moved or deleted.</summary>
internal static class ImmichUploader
{
    private const long BytesPerMebibyte = 1_048_576;
    private static readonly TimeSpan Setup = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Gets how long one upload may take: a fixed allowance for the request and the server's answer, plus the time the file needs at the slowest accepted rate.
    /// The body is streamed, so a slow link is the only reason a large file takes long; the deadline grows with the file instead of cutting a slow multi-gigabyte upload off.
    /// </summary>
    internal static TimeSpan Deadline(long length, int minMiBPerSecond)
        => Setup + TimeSpan.FromSeconds(Math.Ceiling((double)length / BytesPerMebibyte / minMiBPerSecond));

    /// <summary>Uploads the file and returns whether the server created a new asset; <see langword="false"/> means it already held the bytes.</summary>
    /// <exception cref="HttpRequestException">The server refused the upload.</exception>
    /// <exception cref="InvalidDataException">The answer is not in the documented shape.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    internal static async Task<bool> Upload(ImmichApi api, ImmichPhotosDeclaration photos, ImmichSourceFile file, CancellationToken ct)
    {
        var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (stream.ConfigureAwait(false))
        {
            return await Send(api, photos, file, stream, ct).ConfigureAwait(false);
        }
    }

    private static async Task<bool> Send(ImmichApi api, ImmichPhotosDeclaration photos, ImmichSourceFile file, FileStream stream, CancellationToken ct)
    {
        var stamp = file.ModifiedUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        using var content = new MultipartFormDataContent
        {
            { new StringContent(file.Checksum), "deviceAssetId" },
            { new StringContent(photos.DeviceId), "deviceId" },
            { new StringContent(stamp), "fileCreatedAt" },
            { new StringContent(stamp), "fileModifiedAt" },
            { new StreamContent(stream), "assetData", Path.GetFileName(file.Path) }
        };
        var answer = await api.Post("assets", content, file.Checksum, Deadline(stream.Length, photos.MinUploadMiBPerSecond), ct).ConfigureAwait(false) as JsonObject;
        return answer?["status"] is JsonValue status && status.TryGetValue<string>(out var text) && text is "created" or "duplicate"
            ? text == "created" : throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.");
    }
}
