using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SharedKernel.Integrity;

/// <summary>
/// Hashes an ordered list of fields so that two different lists never produce the same input to the hash. Each field is
/// written as a marker byte and, for a present field, its length as four big-endian bytes followed by its bytes, so a field
/// that contains a newline, a colon or the text of another frame cannot move a boundary. An absent field (<see langword="null" />)
/// differs from an empty one. Use it for request fingerprints, content digests and signed artifacts; one instance computes one
/// SHA-256 digest or one HMAC-SHA-256 tag.
/// </summary>
/// <remarks>
/// Hashing is not encryption: a low-entropy field can be guessed from its digest. Order is part of the contract, so a caller
/// must append the same fields in the same order every time and must change its fields (for example by appending a version
/// first) when the meaning of a position changes.
/// </remarks>
public sealed class FramedHash : IDisposable
{
    private const byte AbsentMarker = 0;
    private const byte PresentMarker = 1;

    private readonly IncrementalHash hash;

    private FramedHash(IncrementalHash hash)
    {
        this.hash = hash;
    }

    /// <summary>Starts a SHA-256 digest.</summary>
    /// <returns>A new instance; the caller disposes it.</returns>
    public static FramedHash Sha256() => new(IncrementalHash.CreateHash(HashAlgorithmName.SHA256));

    /// <summary>Starts an HMAC-SHA-256 tag under a key.</summary>
    /// <param name="key">The signing key.</param>
    /// <returns>A new instance; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key" /> is <see langword="null" />.</exception>
    public static FramedHash HmacSha256(HmacSigningKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return new FramedHash(key.CreateAuthenticator());
    }

    /// <summary>Computes the lowercase hexadecimal SHA-256 digest of ordered text fields.</summary>
    /// <param name="fields">The fields in their contract-defined order. A <see langword="null" /> field is absent.</param>
    /// <returns>The lowercase hexadecimal digest.</returns>
    public static string Sha256Hex(params ReadOnlySpan<string?> fields)
    {
        using var framed = Sha256();
        foreach (var field in fields)
        {
            framed.Append(field);
        }

        return framed.FinishHex();
    }

    /// <summary>Appends a text field as UTF-8, or an absent field.</summary>
    /// <param name="value">The text, unchanged: nothing is trimmed or normalized. <see langword="null" /> is absent.</param>
    /// <returns>This instance.</returns>
    public FramedHash Append(string? value)
    {
        if (value is null)
        {
            return AppendAbsent();
        }

        var length = Encoding.UTF8.GetByteCount(value);
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var written = Encoding.UTF8.GetBytes(value, buffer);
            return Append(buffer.AsSpan(0, written));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer.AsSpan(0, length));
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Appends a byte field.</summary>
    /// <param name="value">The bytes. An empty span is a present, empty field.</param>
    /// <returns>This instance.</returns>
    public FramedHash Append(ReadOnlySpan<byte> value)
    {
        Span<byte> header = stackalloc byte[5];
        header[0] = PresentMarker;
        BinaryPrimitives.WriteInt32BigEndian(header[1..], value.Length);
        hash.AppendData(header);
        hash.AppendData(value);
        return this;
    }

    /// <summary>Appends an identifier in its hyphenated lowercase form, or an absent field.</summary>
    /// <param name="value">The identifier, or <see langword="null" /> for an absent field.</param>
    /// <returns>This instance.</returns>
    public FramedHash Append(Guid? value) => Append(value?.ToString("D", CultureInfo.InvariantCulture));

    /// <summary>Appends an integer in invariant decimal form, or an absent field.</summary>
    /// <param name="value">The integer, or <see langword="null" /> for an absent field.</param>
    /// <returns>This instance.</returns>
    public FramedHash Append(int? value) => Append(value?.ToString(CultureInfo.InvariantCulture));

    /// <summary>Appends an integer in invariant decimal form, or an absent field.</summary>
    /// <param name="value">The integer, or <see langword="null" /> for an absent field.</param>
    /// <returns>This instance.</returns>
    public FramedHash Append(long? value) => Append(value?.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Appends an instant in the round-trip form, or an absent field. The offset is part of the text, so an instant restated
    /// with another offset does not keep the hash.
    /// </summary>
    /// <param name="value">The instant, or <see langword="null" /> for an absent field.</param>
    /// <returns>This instance.</returns>
    public FramedHash Append(DateTimeOffset? value) => Append(value?.ToString("O", CultureInfo.InvariantCulture));

    /// <summary>Appends an absent field, which differs from an empty one.</summary>
    /// <returns>This instance.</returns>
    public FramedHash AppendAbsent()
    {
        hash.AppendData([AbsentMarker]);
        return this;
    }

    /// <summary>
    /// Appends the canonical JSON of a value as one field. Canonical JSON writes object properties in ordinal order at every
    /// depth and writes a number that fits <see cref="decimal" /> in its shortest invariant form, so <c>1.0</c>, <c>1.00</c>
    /// and <c>1</c> agree. Other numbers, strings and literals keep their serialized form; arrays keep their order.
    /// The serialized bytes are cleared after use, so a financial payload leaves no copy behind.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="typeInfo">The source-generated metadata that serializes the value.</param>
    /// <returns>This instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="typeInfo" /> is <see langword="null" />.</exception>
    public FramedHash AppendCanonicalJson<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);

        var serialized = JsonSerializer.SerializeToUtf8Bytes(value, typeInfo);
        var canonical = new ArrayBufferWriter<byte>();
        try
        {
            using var document = JsonDocument.Parse(serialized);
            using (var writer = new Utf8JsonWriter(canonical))
            {
                WriteCanonical(document.RootElement, writer);
            }

            return Append(canonical.WrittenSpan);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(serialized);
            canonical.Clear();
        }
    }

    /// <summary>Completes the computation and returns the digest or the tag.</summary>
    /// <returns>The raw bytes.</returns>
    public byte[] Finish() => hash.GetHashAndReset();

    /// <summary>Completes the computation and returns the digest or the tag as lowercase hexadecimal text.</summary>
    /// <returns>The lowercase hexadecimal text.</returns>
    public string FinishHex() => Convert.ToHexStringLower(Finish());

    /// <summary>Completes the computation and compares the result with an expected value in fixed time.</summary>
    /// <param name="expected">The expected raw digest or tag.</param>
    /// <returns><see langword="true" /> when they are equal; the comparison does not tell how much of a guess was right.</returns>
    public bool Matches(ReadOnlySpan<byte> expected)
    {
        var actual = Finish();
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>
    /// Completes the computation and compares the result with an expected lowercase hexadecimal value in fixed time.
    /// </summary>
    /// <param name="expectedHex">The expected digest or tag. A value of another length or with a character outside <c>0-9a-f</c> never matches.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    public bool MatchesHex(string? expectedHex)
    {
        var actual = Finish();
        if (expectedHex is null || expectedHex.Length != actual.Length * 2 || !expectedHex.All(IsLowerHex))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(expectedHex));
    }

    /// <inheritdoc />
    public void Dispose() => hash.Dispose();

    private static bool IsLowerHex(char character) => character is (>= '0' and <= '9') or (>= 'a' and <= 'f');

    private static void WriteCanonical(JsonElement value, Utf8JsonWriter writer)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(static property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(property.Value, writer);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var element in value.EnumerateArray())
                {
                    WriteCanonical(element, writer);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.Number when value.TryGetDecimal(out var number):
                writer.WriteRawValue(number.ToString("G29", CultureInfo.InvariantCulture));
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
