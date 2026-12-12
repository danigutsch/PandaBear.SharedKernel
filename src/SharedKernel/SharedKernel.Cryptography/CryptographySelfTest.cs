using System.Security.Cryptography;

namespace SharedKernel.Cryptography;

/// <summary>Runs published known-answer vectors through the hand-written primitives, so that no account key is chosen with an implementation that is wrong on this machine.</summary>
public static class CryptographySelfTest
{
    // RFC 7693 appendix A: BLAKE2b-512("abc").
    private const string Blake2bAbc = "BA80A53F981C4D0D6A2797B69F12F6E94C212F14685AC4B74B12BB6FDBFFA2D17D87C5392AAB792DC252D5DE4533CC9518D38AA8DBF1925AB92386EDD4009923";

    // RFC 9106 section 5.3: Argon2id, 32 bytes of 0x01, 16 of 0x02, secret 8 of 0x03, data 12 of 0x04, t=3, m=32 KiB, p=4, 32-byte tag.
    private const string Argon2idRfc = "0D640DF58D78766C08C037A34A8B53C9D01EF0452D75B65EB52520E96B01E659";

    // BLAKE2b-512 with a 32-byte key (1, 2, ...) over 300 bytes (i mod 251): two blocks, so the keyed first block and the final-block flag both matter. Computed with Python hashlib.
    private const string Blake2bKeyed = "A214BF598B7993694286EE570BBBBF7E1DF8B34B530F427F68E7531F87A2AB23CCA51ADA6D8554BF0211F95684AA58A7BA3F1F1860263BF54772E7C613BA27A9"; // gitleaks:allow

    // Argon2id with 32 bytes of 0x01, 16 of 0x02, t=1, m=1024 KiB, p=1: segments of 256 blocks, beyond the 128 that the RFC vector reaches. Computed with OpenSSL 3.
    private const string Argon2idLongSegment = "48B609AEF62203B61BE54492997885A2BA4B4BB56C50D98449513E065C1A5E47";

    // HKDF-SHA256 expand of the master key (7i+3 mod 256, 32 bytes) with the labels "enc" and "mac". Computed with Python hmac.
    private const string StretchedEncryption = "F56BBC3E398FD76A90AA57B49F2FC0F258A800FE878349B8C8FFD763EF513207";
    private const string StretchedMac = "2B727D54CA96D61ED0C2371874523764271B5AAD0FDDB82FADE6688B0EFD75B7";

    // A type 2 string whose AES key is 0..31 and whose HMAC key is 100..131, made with OpenSSL enc and Python hmac.
    private const string KnownEncrypted = "2.MjM0NTY3ODk6Ozw9Pj9AQQ==|fvpC6NO4XXhGb5q6m07PDft6UvJNe0QAGVGmSt+g2p4=|5W+wjvaBPZNDXmpbGNmIPGEAVE0vRwjTuReLLFmHaSU=";

    /// <summary>Gets a value indicating whether every vector matches.</summary>
    /// <returns><see langword="true"/> when every vector matches.</returns>
    public static bool Passes()
    {
        var blake = Blake2b.Hash("abc"u8, 64);
        var argon = Argon2id.Derive(Repeat(0x01, 32), Repeat(0x02, 16), new Argon2idParameters(3, 32, 4, 32, Argon2idLimits.Default), Repeat(0x03, 8), Repeat(0x04, 12));
        using var key = new BitwardenKey(Repeat(0x07, 64));
        var sealedText = BitwardenEncString.EncryptText("self-test", key);
        var roundTrip = BitwardenEncString.DecryptText(sealedText, key) == "self-test";
        var pbkdf2 = Rfc2898DeriveBytes.Pbkdf2("password"u8, "salt"u8, 1, HashAlgorithmName.SHA256, 32);
        var keyed = Blake2b.Hash(Enumerable.Range(0, 300).Select(static i => (byte)(i % 251)).ToArray(), 64, Enumerable.Range(1, 32).Select(static i => (byte)i).ToArray());
        var longSegment = Argon2id.Derive(Repeat(0x01, 32), Repeat(0x02, 16), new Argon2idParameters(1, 1024, 1, 32, Argon2idLimits.Default));
        using var stretched = BitwardenKeys.Stretch(Enumerable.Range(0, 32).Select(static i => (byte)((7 * i) + 3)).ToArray());
        var material = Enumerable.Range(0, 32).Select(static i => (byte)i).Concat(Enumerable.Range(100, 32).Select(static i => (byte)i)).ToArray();
        using var known = new BitwardenKey(material);
        var opened = BitwardenEncString.DecryptText(KnownEncrypted, known);
        return Passes(blake, argon, roundTrip, pbkdf2) && Passes(keyed, longSegment, stretched.Encryption.ToArray(), stretched.Mac.ToArray(), opened);
    }

    /// <summary>Compares the four results with their published values.</summary>
    /// <param name="blake">BLAKE2b-512 of <c>abc</c>.</param>
    /// <param name="argon">The Argon2id tag of RFC 9106 section 5.3.</param>
    /// <param name="roundTrip">Whether an encrypted string opened again.</param>
    /// <param name="pbkdf2">PBKDF2-HMAC-SHA256 of <c>password</c> and <c>salt</c> with one iteration.</param>
    internal static bool Passes(byte[] blake, byte[] argon, bool roundTrip, byte[] pbkdf2)
        => Matches(blake, Blake2bAbc) && Matches(argon, Argon2idRfc) && roundTrip
            && Matches(pbkdf2, "120FB6CFFCF8B32C43E7225256C4F837A86548C92CCC35480805987CB70BE17B");

    /// <summary>Compares the five results of the second group with values that two other implementations produced.</summary>
    /// <param name="keyed">The keyed two-block BLAKE2b-512 digest.</param>
    /// <param name="longSegment">The Argon2id tag with segments of 256 blocks.</param>
    /// <param name="encryption">The first half of the stretched key.</param>
    /// <param name="mac">The second half of the stretched key.</param>
    /// <param name="opened">The text of the fixed encrypted string.</param>
    internal static bool Passes(byte[] keyed, byte[] longSegment, byte[] encryption, byte[] mac, string opened)
        => Matches(keyed, Blake2bKeyed) && Matches(longSegment, Argon2idLongSegment) && Matches(encryption, StretchedEncryption) && Matches(mac, StretchedMac) && opened == "known answer value";

    private static bool Matches(byte[] actual, string expected) => CryptographicOperations.FixedTimeEquals(actual, Convert.FromHexString(expected));

    private static byte[] Repeat(byte value, int count) => Enumerable.Repeat(value, count).ToArray();

    /// <summary>Gets a short label for a failed self-test, never revealing any key material.</summary>
    public const string Failure = "The built-in cryptography self-test failed; no account was touched.";
}
