using System.Security.Cryptography;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves the type 2 encrypted string: round trips, the MAC verified before anything is decrypted, one refusal for every failure, and wiping.</summary>
public sealed class BitwardenEncStringTests
{
    private const string Refusal = "The encrypted value could not be verified.";

    [Fact]
    public void Text_and_bytes_round_trip_including_empty_and_non_ascii_values()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));

        // Act, Assert
        foreach (var text in new[] { string.Empty, "a", "sixteen byte txt", "longer than one block of sixteen bytes", "äß\U0001F510" })
        {
            BitwardenEncString.DecryptText(BitwardenEncString.EncryptText(text, key), key).ShouldBe(text);
        }
    }

    [Fact]
    public void The_layout_is_type_two_with_a_sixteen_byte_iv_block_padded_ciphertext_and_a_thirty_two_byte_mac()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));

        // Act
        var encoded = BitwardenEncString.Encrypt("abc"u8, key);

        // Assert
        encoded.ShouldStartWith("2.", StringComparison.Ordinal);
        var parts = encoded[2..].Split('|');
        parts.Length.ShouldBe(3);
        Convert.FromBase64String(parts[0]).Length.ShouldBe(16);
        Convert.FromBase64String(parts[1]).Length.ShouldBe(16);
        Convert.FromBase64String(parts[2]).Length.ShouldBe(32);
        BitwardenEncString.Encrypt("abc"u8, key).ShouldNotBe(encoded);
    }

    [Fact]
    public void A_fixed_iv_gives_the_value_that_aes_cbc_and_hmac_define()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var iv = CryptographyVectors.Repeat(1, 16);
        var encoded = BitwardenEncString.Encrypt("abc"u8, key, iv);
        using var aes = Aes.Create();
        aes.Key = CryptographyVectors.Repeat(7, 32);
        var cipher = aes.EncryptCbc("abc"u8, iv, PaddingMode.PKCS7);

        // Act
        var mac = HMACSHA256.HashData(CryptographyVectors.Repeat(7, 32), iv.Concat(cipher).ToArray());

        // Assert
        encoded.ShouldBe($"2.{Convert.ToBase64String(iv)}|{Convert.ToBase64String(cipher)}|{Convert.ToBase64String(mac)}");
    }

    [Fact]
    public void The_first_half_of_the_key_encrypts_and_the_second_half_authenticates()
    {
        // Arrange
        var material = CryptographyVectors.Repeat(1, 32).Concat(CryptographyVectors.Repeat(2, 32)).ToArray();
        var swapped = CryptographyVectors.Repeat(2, 32).Concat(CryptographyVectors.Repeat(1, 32)).ToArray();
        using var key = new BitwardenKey(material);
        using var other = new BitwardenKey(swapped);
        var iv = CryptographyVectors.Repeat(9, 16);
        var encoded = BitwardenEncString.Encrypt("abc"u8, key, iv);
        using var aes = Aes.Create();
        aes.Key = CryptographyVectors.Repeat(1, 32);
        var cipher = aes.EncryptCbc("abc"u8, iv, PaddingMode.PKCS7);

        // Act
        var mac = HMACSHA256.HashData(CryptographyVectors.Repeat(2, 32), iv.Concat(cipher).ToArray());

        // Assert
        encoded.ShouldBe($"2.{Convert.ToBase64String(iv)}|{Convert.ToBase64String(cipher)}|{Convert.ToBase64String(mac)}");
        BitwardenEncString.DecryptText(encoded, key).ShouldBe("abc");
        Action open = () => BitwardenEncString.Decrypt(encoded, other);
        open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
    }

    [Fact]
    public void Every_single_bit_flip_in_the_iv_the_ciphertext_or_the_mac_is_refused_with_the_same_message()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var encoded = BitwardenEncString.Encrypt("a secret value that spans two blocks"u8, key);
        var parts = encoded[2..].Split('|').Select(Convert.FromBase64String).ToArray();
        var refused = 0;

        // Act
        for (var part = 0; part < 3; part++)
        {
            for (var bit = 0; bit < parts[part].Length * 8; bit++)
            {
                var copy = parts.Select(static bytes => (byte[])bytes.Clone()).ToArray();
                copy[part][bit / 8] ^= (byte)(1 << (bit % 8));
                var tampered = "2." + string.Join('|', copy.Select(Convert.ToBase64String));
                Action open = () => BitwardenEncString.Decrypt(tampered, key);
                open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
                refused++;
            }
        }

        // Assert
        refused.ShouldBe((16 + 48 + 32) * 8);
    }

    [Fact]
    public void Another_key_a_wrong_prefix_and_malformed_text_are_all_refused_with_the_same_message()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        using var other = new BitwardenKey(CryptographyVectors.Repeat(8, 64));
        var encoded = BitwardenEncString.Encrypt("abc"u8, key);
        var parts = encoded[2..].Split('|');
        var sixteen = Convert.ToBase64String(new byte[16]);
        var thirtyTwo = Convert.ToBase64String(new byte[32]);
        var candidates = new[]
        {
            encoded, string.Empty, "2.", "3." + encoded[2..], "2" + encoded[2..], encoded[2..], "2." + parts[0] + "|" + parts[1], "2." + parts[0] + "|" + parts[1] + "|" + parts[2] + "|" + parts[2],
            "2.!!!|" + parts[1] + "|" + parts[2], "2." + parts[0] + "|!!!|" + parts[2], "2." + parts[0] + "|" + parts[1] + "|!!!",
            "2." + Convert.ToBase64String(new byte[15]) + "|" + parts[1] + "|" + parts[2], "2." + Convert.ToBase64String(new byte[17]) + "|" + parts[1] + "|" + parts[2],
            "2." + parts[0] + "|" + parts[1] + "|" + Convert.ToBase64String(new byte[31]), "2." + parts[0] + "|" + parts[1] + "|" + Convert.ToBase64String(new byte[33]),
            "2." + sixteen + "||" + thirtyTwo, "2." + sixteen + "|" + Convert.ToBase64String(new byte[15]) + "|" + thirtyTwo, "2." + sixteen + "|" + Convert.ToBase64String(new byte[17]) + "|" + thirtyTwo,
            new string('A', 4_194_305), "2." + new string('A', 4_194_304),
        };

        // Act, Assert
        foreach (var candidate in candidates)
        {
            Action open = () => BitwardenEncString.Decrypt(candidate, other);
            open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
        }

        BitwardenEncString.Decrypt(encoded, key).ShouldBe("abc"u8.ToArray());
    }

    [Fact]
    public void A_valid_mac_over_ciphertext_with_invalid_padding_or_invalid_utf8_is_refused_with_the_same_message()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var iv = new byte[16];
        var junk = CryptographyVectors.Repeat(3, 16);
        var mac = HMACSHA256.HashData(key.Mac.ToArray(), iv.Concat(junk).ToArray());
        var badPadding = $"2.{Convert.ToBase64String(iv)}|{Convert.ToBase64String(junk)}|{Convert.ToBase64String(mac)}";

        // Act
        Action padding = () => BitwardenEncString.Decrypt(badPadding, key);

        // Assert
        padding.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
        var invalidUtf8 = BitwardenEncString.Encrypt([0xff, 0xfe, 0xfd], key);
        Action text = () => BitwardenEncString.DecryptText(invalidUtf8, key);
        text.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
    }

    [Fact]
    public void The_plaintext_buffers_are_wiped_after_encrypting_and_after_decrypting_text()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        byte[]? encrypted = null;

        // Act
        var sealedValue = BitwardenEncString.EncryptText("hunter2-secret", key, bytes => encrypted = bytes);

        // Assert
        encrypted.ShouldNotBeNull();
        encrypted.Length.ShouldBe(14);
        encrypted.All(static b => b == 0).ShouldBeTrue();
        byte[]? decrypted = null;
        BitwardenEncString.DecryptText(sealedValue, key, bytes => decrypted = bytes).ShouldBe("hunter2-secret");
        decrypted.ShouldNotBeNull();
        decrypted.Length.ShouldBe(14);
        decrypted.All(static b => b == 0).ShouldBeTrue();
    }

    [Fact]
    public void The_refusal_is_one_stable_message_that_names_no_input()
    {
        // Act, Assert
        BitwardenEncString.Refused().Message.ShouldBe(Refusal);
    }
}
