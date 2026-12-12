namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Text shaped like age secret keys, which no key generator produced.</summary>
internal static class FakeKeys
{
    // Split in two so that secret scanners, which match the whole key shape, do not report this fake key.

    /// <summary>A well-formed age secret key made of the letter Q.</summary>
    public const string Secret = "AGE-SECRET-KEY-" + "1QQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQQ";

    /// <summary><see cref="Secret"/> in lowercase.</summary>
    public const string LowercaseSecret = "age-secret-key-" + "1qqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqqq";

    /// <summary>A well-formed age secret key that uses every Bech32 character.</summary>
    public const string Varied = "AGE-SECRET-KEY-" + "1QPZRY9X8GF2TVDW0S3JN54KHCE6MUA7LQPZRY9X8GF2TVDW0S3JN54KHCE";
}
