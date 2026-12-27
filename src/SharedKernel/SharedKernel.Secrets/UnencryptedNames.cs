using System.Text;
using System.Text.Json;

namespace SharedKernel.Secrets;

/// <summary>Finds member names that make sops leave a value in clear.</summary>
internal static class UnencryptedNames
{
    private const string Suffix = "_unencrypted";
    private const string Refusal = "sops would leave a part of the content in clear, because a member name ends in " + Suffix + ". Nothing was written.";

    /// <summary>Returns why content must not be encrypted, or <see langword="null"/>. The reason holds no content.</summary>
    /// <remarks>YAML is refused when it holds the suffix anywhere, because no parser reads its names here.</remarks>
    public static string? Problem(SopsFormat format, ReadOnlySpan<byte> plaintext)
    {
        if (format != SopsFormat.Json)
        {
            return plaintext.IndexOf(Encoding.UTF8.GetBytes(Suffix)) >= 0 ? Refusal : null;
        }

        try
        {
            var reader = new Utf8JsonReader(plaintext);
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName && reader.GetString()!.EndsWith(Suffix, StringComparison.Ordinal))
                {
                    return Refusal;
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // WHY: The exception can quote the content.
            return "The content is not valid JSON.";
        }
    }

    /// <summary>
    /// Returns why an encrypted document must not be written, or <see langword="null"/>. It catches a YAML name that the plaintext spelled with
    /// escapes; the metadata of sops names the suffix only as a value.
    /// </summary>
    public static string? EncryptedProblem(SopsFormat format, string document) =>
        format != SopsFormat.Json && ((string[])[":", "\":", "\':"]).Any(end => document.Contains(Suffix + end, StringComparison.Ordinal)) ? Refusal : null;
}
