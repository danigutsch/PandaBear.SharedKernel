using System.Text;

namespace SharedKernel.Secrets;

/// <summary>Compares the recipient labels of an encrypted document with a creation rule.</summary>
internal static class RecipientLabels
{
    /// <summary>Returns why the encrypted bytes do not carry exactly the recipients of a rule, or <see langword="null"/>.</summary>
    public static string? Problem(byte[] ciphertext, SopsFormat format, SopsCreationRule rule)
    {
        string text;
        try
        {
            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(ciphertext);
        }
        catch (DecoderFallbackException)
        {
            return "The file is not UTF-8 text.";
        }

        var holders = SopsMetadataReader.ReadDirectAge(text, format);
        if (holders.IsFailure)
        {
            return holders.ErrorDetails.Detail;
        }

        var verification = RecipientVerification.Compare(holders.Value, rule);
        return verification.IsExact
            ? null
            : $"The file does not carry exactly the recipients of its creation rule: {string.Join("; ", verification.Differences())}.";
    }
}
