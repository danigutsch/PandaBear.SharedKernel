namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>Computes canonical JSON digests of the test payloads.</summary>
internal static class PayloadFingerprints
{
    /// <summary>Returns the lowercase hexadecimal digest of the canonical JSON of a payment payload.</summary>
    /// <param name="payment">The payload.</param>
    /// <returns>The digest.</returns>
    internal static string Canonical(PaymentPayload payment)
    {
        using var hash = FramedHash.Sha256();
        return hash.AppendCanonicalJson(payment, PayloadJson.Default.PaymentPayload).FinishHex();
    }
}
