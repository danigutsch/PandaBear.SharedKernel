namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the one-time password against the RFC 6238 test vectors and the shape checks that the check relies on.</summary>
public sealed class RecoveryTotpTests
{
    // The published RFC 6238 Appendix B seed (ASCII "12345678901234567890" in base32): a public test vector, not a credential.
    private const string Rfc6238Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"; // gitleaks:allow

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    public void Codes_match_the_rfc_vectors_for_the_sha1_secret(long seconds, string expected)
    {
        // Act, Assert
        RecoveryTotp.Code(Rfc6238Secret, DateTimeOffset.FromUnixTimeSeconds(seconds)).ShouldBe(expected);
    }

    [Fact]
    public void A_lower_case_secret_gives_the_same_code()
    {
        // Act, Assert
        RecoveryTotp.Code(Rfc6238Secret.ToUpperInvariant(), DateTimeOffset.FromUnixTimeSeconds(59)).ShouldBe(RecoveryTotp.Code("gezdgnbvgy3tqojqgezdgnbvgy3tqojq", DateTimeOffset.FromUnixTimeSeconds(59)));
    }

    [Theory]
    [InlineData("JBSWY3DPEHPK3PXP", true)]
    [InlineData("jbswy3dpehpk3pxp", true)]
    [InlineData("TOO-SHORT", false)]
    [InlineData("JBSWY3DPEHPK3PX1", false)]
    [InlineData("TODO", false)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567", true)]
    public void Only_a_base32_secret_of_sensible_length_is_accepted(string value, bool expected)
    {
        // Act, Assert
        RecoveryTotp.IsSecret(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public void The_length_of_a_secret_is_bounded_on_both_sides(int length, bool expected)
    {
        // Act, Assert
        RecoveryTotp.IsSecret(new string('A', length)).ShouldBe(expected);
    }

    [Fact]
    public void A_longer_secret_decodes_to_the_full_key_for_the_code()
    {
        // Act, Assert
        // WHY: Reference values computed independently with the standard library of another language: a 10-byte key and a 40-byte key.
        RecoveryTotp.Code("JBSWY3DPEHPK3PXP", DateTimeOffset.FromUnixTimeSeconds(1_700_000_000)).ShouldBe("324550");
        RecoveryTotp.Code(Rfc6238Secret + Rfc6238Secret, DateTimeOffset.FromUnixTimeSeconds(59)).ShouldBe("440963");
    }

    [Theory]
    [InlineData(0, 30.1)]
    [InlineData(29_900, 0.2)]
    [InlineData(15_000, 15.1)]
    public void The_wait_ends_just_after_the_next_step_begins(long milliseconds, double seconds)
    {
        // Act, Assert
        RecoveryTotp.UntilFreshStep(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)).TotalSeconds.ShouldBeInRange(seconds - 0.001, seconds + 0.001);
    }

    [Theory]
    [InlineData(true, 16, 16, 32, true)]
    [InlineData(true, 15, 16, 32, false)]
    [InlineData(true, 16, 0, 32, false)]
    [InlineData(true, 16, 17, 32, false)]
    [InlineData(true, 16, 16, 31, false)]
    public void An_encrypted_string_must_have_the_shape_of_type_2(bool typed, int iv, int body, int mac, bool expected)
    {
        // Act
        var value = (typed ? "2." : "1.") + Convert.ToBase64String(new byte[iv]) + "|" + Convert.ToBase64String(new byte[body]) + "|" + Convert.ToBase64String(new byte[mac]);

        // Assert
        RecoveryEncString.IsWellFormed(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plain text")]
    [InlineData("1.AAAA|BBBB|CCCC")]
    [InlineData("2.AAAA|BBBB")]
    [InlineData("2.!!!|???|***")]
    public void Anything_else_is_not_an_encrypted_string(string? value)
    {
        // Act, Assert
        RecoveryEncString.IsWellFormed(value).ShouldBeFalse();
    }
}
