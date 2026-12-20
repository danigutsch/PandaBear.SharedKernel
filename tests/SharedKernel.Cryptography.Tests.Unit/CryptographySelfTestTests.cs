namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves that the built-in self-test passes on a correct implementation and says nothing secret when it does not.</summary>
public sealed class CryptographySelfTestTests
{
    [Fact]
    public void The_published_vectors_pass()
    {
        // Act, Assert
        CryptographySelfTest.Passes().ShouldBeTrue();
    }

    [Fact]
    public void The_failure_text_says_that_no_account_was_touched()
    {
        // Act, Assert
        CryptographySelfTest.Failure.ShouldBe("The built-in cryptography self-test failed; no account was touched.");
    }

    [Fact]
    public void Each_of_the_four_results_alone_decides_the_outcome()
    {
        // Arrange
        var blake = Blake2b.Hash("abc"u8, 64);
        var argon = Argon2idCalls.Derive(CryptographyVectors.Repeat(1, 32), CryptographyVectors.Repeat(2, 16), 3, 32, 4, 32, Argon2idLimits.Default, CryptographyVectors.Repeat(3, 8), CryptographyVectors.Repeat(4, 12));

        // Act
        var pbkdf2 = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("password"u8, "salt"u8, 1, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);

        // Assert
        CryptographySelfTest.Passes(blake, argon, true, pbkdf2).ShouldBeTrue();
        CryptographySelfTest.Passes(new byte[64], argon, true, pbkdf2).ShouldBeFalse();
        CryptographySelfTest.Passes(blake, new byte[32], true, pbkdf2).ShouldBeFalse();
        CryptographySelfTest.Passes(blake, argon, false, pbkdf2).ShouldBeFalse();
        CryptographySelfTest.Passes(blake, argon, true, new byte[32]).ShouldBeFalse();
        CryptographySelfTest.Passes(new byte[64], new byte[32], false, new byte[32]).ShouldBeFalse();
    }

    [Fact]
    public void Each_of_the_five_extended_results_alone_decides_the_outcome()
    {
        // Arrange
        var keyed = Blake2b.Hash(Enumerable.Range(0, 300).Select(static i => (byte)(i % 251)).ToArray(), 64, Enumerable.Range(1, 32).Select(static i => (byte)i).ToArray());
        var longSegment = Argon2idCalls.Derive(CryptographyVectors.Repeat(1, 32), CryptographyVectors.Repeat(2, 16), 1, 1024, 1, 32, Argon2idLimits.Default);
        using var stretched = BitwardenKeys.Stretch(Enumerable.Range(0, 32).Select(static i => (byte)((7 * i) + 3)).ToArray());
        var encryption = stretched.Encryption.ToArray();

        // Act
        var mac = stretched.Mac.ToArray();

        // Assert
        CryptographySelfTest.Passes(keyed, longSegment, encryption, mac, "known answer value").ShouldBeTrue();
        CryptographySelfTest.Passes(new byte[64], longSegment, encryption, mac, "known answer value").ShouldBeFalse();
        CryptographySelfTest.Passes(keyed, new byte[32], encryption, mac, "known answer value").ShouldBeFalse();
        CryptographySelfTest.Passes(keyed, longSegment, new byte[32], mac, "known answer value").ShouldBeFalse();
        CryptographySelfTest.Passes(keyed, longSegment, encryption, new byte[32], "known answer value").ShouldBeFalse();
        CryptographySelfTest.Passes(keyed, longSegment, encryption, mac, "other").ShouldBeFalse();
        CryptographySelfTest.Passes(keyed, longSegment, mac, encryption, "known answer value").ShouldBeFalse();
    }

    [Fact]
    public void The_whole_self_test_runs_in_well_under_a_second()
    {
        // Act, Assert
        CryptographySelfTest.Passes().ShouldBeTrue();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        CryptographySelfTest.Passes().ShouldBeTrue();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }
}
