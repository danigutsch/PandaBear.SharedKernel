using System.Buffers;
using System.Text;

namespace SharedKernel.HttpClients;

/// <summary>Reads the JSON body of a response within a size limit.</summary>
internal static class HttpJsonBody
{
    /// <summary>The largest JSON body, in bytes, that a response may have.</summary>
    public const int MaximumBytes = 1024 * 1024;

    private const int ReadBufferBytes = 16 * 1024;

    /// <summary>Returns whether the content declares a JSON media type.</summary>
    public static bool HasJsonContentType(HttpContent content)
    {
        var mediaType = content.Headers.ContentType?.MediaType;
        return string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase)
            || (mediaType?.EndsWith("+json", StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>Reads the response body up to <paramref name="limit" /> bytes and reports whether it was malformed or the transport failed while reading.</summary>
    public static async Task<(string? Content, bool Malformed, bool TransportFailed)> Read(
        HttpContent content,
        int limit,
        CancellationToken ct)
    {
        if (content.Headers.ContentLength > limit)
        {
            return (null, Malformed: true, TransportFailed: false);
        }

        try
        {
            using var source = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            var contentLength = content.Headers.ContentLength;
            var initialCapacity = contentLength.HasValue && contentLength.Value > 0 && contentLength.Value <= limit
                ? (int)contentLength.Value
                : 0;
            using var buffer = new MemoryStream(initialCapacity);
            var rentedBuffer = ArrayPool<byte>.Shared.Rent(ReadBufferBytes);
            try
            {
                while (true)
                {
                    var remainingBytes = limit - (int)buffer.Length;
                    var readLength = Math.Min(rentedBuffer.Length, remainingBytes + 1);
                    var bytesRead = await source.ReadAsync(
                        rentedBuffer.AsMemory(0, readLength),
                        ct).ConfigureAwait(false);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    if (bytesRead > remainingBytes)
                    {
                        return (null, Malformed: true, TransportFailed: false);
                    }

                    await buffer.WriteAsync(rentedBuffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                }

                buffer.Position = 0;
                using var reader = new StreamReader(
                    buffer,
                    GetEncoding(content),
                    detectEncodingFromByteOrderMarks: true,
                    bufferSize: 1024,
                    leaveOpen: true);
                var body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
                return (body, Malformed: false, TransportFailed: false);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rentedBuffer);
            }
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException)
        {
            return (null, Malformed: false, TransportFailed: true);
        }
        catch (ArgumentException)
        {
            return (null, Malformed: true, TransportFailed: false);
        }
    }

    private static Encoding GetEncoding(HttpContent content)
    {
        var charset = content.Headers.ContentType?.CharSet;
        return string.IsNullOrWhiteSpace(charset)
            ? Encoding.UTF8
            : Encoding.GetEncoding(charset.Trim('"'));
    }
}
