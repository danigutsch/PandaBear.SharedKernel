using System.Text;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves the master key, the server-side hash and the stretched keys against values that OpenSSL and Python computed independently.</summary>
public sealed class BitwardenKeysTests
{
    [Fact]
    public void Every_scheme_vector_matches_for_both_key_derivation_functions()
    {
        // Act
        var cases = CryptographyVectors.SchemeCases;

        // Assert
        cases.Select(static item => CryptographyVectors.Text(item, "kind")).Distinct().Order().ToArray().ShouldBe(["argon2id", "pbkdf2"]);
        foreach (var item in cases)
        {
            var password = Encoding.UTF8.GetBytes(CryptographyVectors.Text(item, "password"));
            var kdf = CryptographyVectors.Settings(item);
            var master = BitwardenKeys.MasterKey(password, CryptographyVectors.Text(item, "email"), kdf);
            Convert.ToHexStringLower(master).ShouldBe(CryptographyVectors.Text(item, "masterKey"));
            BitwardenKeys.MasterPasswordHash(master, password).ShouldBe(CryptographyVectors.Text(item, "masterPasswordHash"));
            using var stretched = BitwardenKeys.Stretch(master);
            Convert.ToHexStringLower(stretched.Encryption).ShouldBe(CryptographyVectors.Text(item, "encKey"));
            Convert.ToHexStringLower(stretched.Mac).ShouldBe(CryptographyVectors.Text(item, "macKey"));
            BitwardenEncString.Decrypt(CryptographyVectors.Text(item, "encString"), stretched).ShouldBe(CryptographyVectors.Bytes(item, "plaintext"));
        }
    }

    [Fact]
    public void The_email_is_trimmed_and_lower_cased_before_it_becomes_the_salt()
    {
        // Arrange
        var kdf = new BitwardenKdf(false, 100_000, 0, 0);

        // Act
        var plain = BitwardenKeys.MasterKey("pw"u8, "sync@example.test", kdf);

        // Assert
        BitwardenKeys.MasterKey("pw"u8, "  SYNC@Example.Test\t", kdf).ShouldBe(plain);
        BitwardenKeys.MasterKey("pw"u8, "other@example.test", kdf).ShouldNotBe(plain);
        BitwardenKeys.MasterKey("pW"u8, "sync@example.test", kdf).ShouldNotBe(plain);
    }

    [Fact]
    public void Argon2id_salts_with_the_hash_of_the_normalized_email_and_converts_mebibytes_to_kibibytes()
    {
        // Arrange
        var kdf = new BitwardenKdf(true, 2, 16, 1);

        // Act
        var expected = Argon2idCalls.Derive("pw"u8, System.Security.Cryptography.SHA256.HashData("sync@example.test"u8), 2, 16 * 1024, 1, 32, Argon2idLimits.Bitwarden);

        // Assert
        BitwardenKeys.MasterKey("pw"u8, " Sync@example.test", kdf).ShouldBe(expected);
    }

    [Fact]
    public void The_master_password_hash_binds_both_the_key_and_the_password()
    {
        // Arrange
        var key = new byte[32];

        // Act
        var baseline = BitwardenKeys.MasterPasswordHash(key, "pw"u8);

        // Assert
        Convert.FromBase64String(baseline).Length.ShouldBe(32);
        BitwardenKeys.MasterPasswordHash(key, "pw2"u8).ShouldNotBe(baseline);
        key[0] = 1;
        BitwardenKeys.MasterPasswordHash(key, "pw"u8).ShouldNotBe(baseline);
    }

    [Fact]
    public void The_stretched_halves_differ_and_are_each_thirty_two_bytes()
    {
        // Act
        using var stretched = BitwardenKeys.Stretch(new byte[32]);

        // Assert
        stretched.Encryption.Length.ShouldBe(32);
        stretched.Mac.Length.ShouldBe(32);
        stretched.Encryption.SequenceEqual(stretched.Mac).ShouldBeFalse();
        stretched.Bytes.Length.ShouldBe(64);
    }

    [Theory]
    [InlineData(true, 2, 16, 1, 1024, true)]
    [InlineData(true, 10, 1024, 16, 1024, true)]
    [InlineData(true, 1, 16, 1, 1024, false)]
    [InlineData(true, 11, 16, 1, 1024, false)]
    [InlineData(true, 2, 15, 1, 1024, false)]
    [InlineData(true, 2, 1025, 1, 2048, false)]
    [InlineData(true, 2, 64, 1, 63, false)]
    [InlineData(true, 2, 64, 1, 64, true)]
    [InlineData(true, 2, 16, 0, 1024, false)]
    [InlineData(true, 2, 16, 17, 1024, false)]
    [InlineData(false, 100_000, 0, 0, 1024, true)]
    [InlineData(false, 2_000_000, 0, 0, 1024, true)]
    [InlineData(false, 99_999, 0, 0, 1024, false)]
    [InlineData(false, 2_000_001, 0, 0, 1024, false)]
    [InlineData(false, 100_000, 16, 0, 1024, false)]
    [InlineData(false, 100_000, 0, 1, 1024, false)]
    public void Settings_are_accepted_exactly_inside_the_ranges(bool argon, int iterations, int memory, int lanes, int ceiling, bool accepted)
    {
        // Arrange
        var kdf = new BitwardenKdf(argon, iterations, memory, lanes);
        Action validate = () => kdf.Validate(ceiling);

        // Act
        if (accepted)
        {
            validate();
        }
        else
        {
            validate.ShouldThrow<InvalidDataException>();
        }
    }

    [Fact]
    public void The_type_identifier_is_zero_for_pbkdf2_and_one_for_argon2id()
    {
        // Act, Assert
        new BitwardenKdf(false, 100_000, 0, 0).Type.ShouldBe(0);
        new BitwardenKdf(true, 2, 16, 1).Type.ShouldBe(1);
    }

    [Fact]
    public void A_key_is_exactly_sixty_four_bytes_and_disposing_wipes_it()
    {
        // Act
        Action tooShort = () => new BitwardenKey(new byte[63]).Dispose();

        // Assert
        tooShort.ShouldThrow<ArgumentException>();
        Action tooLong = () => new BitwardenKey(new byte[65]).Dispose();
        tooLong.ShouldThrow<ArgumentException>();
        var key = new BitwardenKey(CryptographyVectors.Repeat(9, 64));
        key.ToString().ShouldNotContain("9", StringComparison.Ordinal);
        key.Bytes.ToArray().All(static b => b == 9).ShouldBeTrue();
        key.Dispose();
        key.Bytes.ToArray().All(static b => b == 0).ShouldBeTrue();
    }

    [Fact]
    public void Generated_keys_are_random_and_split_into_halves()
    {
        // Arrange
        using var a = BitwardenKey.Generate();

        // Act
        using var b = BitwardenKey.Generate();

        // Assert
        a.Bytes.SequenceEqual(b.Bytes).ShouldBeFalse();
        a.Bytes[..32].SequenceEqual(a.Encryption).ShouldBeTrue();
        a.Bytes[32..].SequenceEqual(a.Mac).ShouldBeTrue();
        a.Bytes.ToArray().Any(static x => x != 0).ShouldBeTrue();
    }

    [Fact]
    public void Refusals_name_the_settings_that_were_out_of_range()
    {
        // Act
        Action argon = () => new BitwardenKdf(true, 1, 16, 1).Validate(1024);

        // Assert
        argon.ShouldThrow<InvalidDataException>().Message.ShouldStartWith("The Argon2id settings are outside the supported ranges", StringComparison.Ordinal);
        Action pbkdf2 = () => new BitwardenKdf(false, 1, 0, 0).Validate(1024);
        pbkdf2.ShouldThrow<InvalidDataException>().Message.ShouldStartWith("The PBKDF2 settings are outside the supported range", StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_names_its_length_when_refused_and_never_prints_itself()
    {
        // Act
        Action wrong = () => new BitwardenKey(new byte[10]).Dispose();

        // Assert
        wrong.ShouldThrow<ArgumentException>().Message.ShouldContain("64 bytes", StringComparison.Ordinal);
        using var key = new BitwardenKey(CryptographyVectors.Repeat(9, 64));
        key.ToString().ShouldBe("BitwardenKey(redacted)");
    }

    [Fact]
    public void Key_material_lives_on_the_pinned_object_heap()
    {
        // Arrange
        using var constructed = new BitwardenKey(CryptographyVectors.Repeat(9, 64));

        // Act
        using var generated = BitwardenKey.Generate();

        // Assert
        foreach (var key in new[] { constructed, generated })
        {
            var material = (byte[])typeof(BitwardenKey).GetField("material", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(key)!;
            GC.GetGeneration(material).ShouldBe(GC.MaxGeneration);
        }
    }

    [Fact]
    public void A_memory_size_that_overflows_when_converted_to_kibibytes_is_refused_instead_of_wrapping_to_a_valid_size()
    {
        // Arrange
        var wraps = new BitwardenKdf(true, 2, (1 << 22) + 16, 1);

        // Act
        Action derive = () => BitwardenKeys.MasterKey("pw"u8, "a@example.test", wraps);

        // Assert
        derive.ShouldThrow<OverflowException>();
    }

    [Fact]
    public void The_working_buffers_of_the_derived_values_are_wiped_before_the_methods_return()
    {
        // Arrange
        byte[]? hashBuffer = null;
        var master = BitwardenKeys.MasterKey("pw"u8, "a@example.test", new BitwardenKdf(false, 100_000, 0, 0));

        // Act
        var hash = BitwardenKeys.MasterPasswordHash(master, "pw"u8, buffer => hashBuffer = buffer);

        // Assert
        hashBuffer.ShouldNotBeNull().Length.ShouldBe(32);
        hashBuffer.All(static b => b == 0).ShouldBeTrue();
        hash.ShouldBe(BitwardenKeys.MasterPasswordHash(master, "pw"u8));
        byte[]? stretchBuffer = null;
        using var stretched = BitwardenKeys.Stretch(master, buffer => stretchBuffer = buffer);
        stretchBuffer.ShouldNotBeNull().Length.ShouldBe(64);
        stretchBuffer.All(static b => b == 0).ShouldBeTrue();
        stretched.Bytes.ToArray().All(static b => b == 0).ShouldBeFalse();
    }
}
