using System.Security.Cryptography;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves that a string whose MAC is valid but whose parts have an impossible shape is still refused with the single refusal, and that the size bound applies to large but otherwise valid input.</summary>
public sealed class BitwardenEncStringCraftedTests
{
    private const string Refusal = "The encrypted value could not be verified.";

    [Theory]
    [InlineData(0, 16)]
    [InlineData(15, 16)]
    [InlineData(17, 16)]
    [InlineData(16, 0)]
    [InlineData(16, 15)]
    [InlineData(16, 17)]
    [InlineData(16, 32)]
    public void Every_shape_other_than_a_sixteen_byte_iv_and_whole_blocks_is_refused_even_with_a_valid_mac(int ivLength, int cipherLength)
    {
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var value = CryptographyTestHelpers.Craft(key, CryptographyVectors.Repeat(1, ivLength), CryptographyVectors.Repeat(2, cipherLength));
        Action open = () => BitwardenEncString.Decrypt(value, key);
        open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
    }

    [Fact]
    public void A_shorter_or_longer_mac_is_refused()
    {
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var valid = BitwardenEncString.Encrypt("abc"u8, key).Split('|');
        foreach (var mac in new[] { Convert.FromBase64String(valid[2])[..31], [.. Convert.FromBase64String(valid[2]), 0], [] })
        {
            Action open = () => BitwardenEncString.Decrypt($"{valid[0]}|{valid[1]}|{Convert.ToBase64String(mac)}", key);
            open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
        }
    }

    [Fact]
    public void A_missing_or_extra_part_and_an_unreadable_part_are_refused()
    {
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var valid = BitwardenEncString.Encrypt("abc"u8, key);
        var parts = valid.Split('|');
        foreach (var value in new[] { $"{parts[0]}|{parts[1]}", valid + "|AAAA", $"{parts[0]}|!!|{parts[2]}", $"{parts[0]}|{parts[1]}|!!", $"!!|{parts[1]}|{parts[2]}", "2.", string.Empty })
        {
            Action open = () => BitwardenEncString.Decrypt(value, key);
            open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
        }
    }

    [Fact]
    public void A_valid_string_larger_than_the_bound_is_refused_and_a_smaller_one_opens()
    {
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var large = BitwardenEncString.Encrypt(new byte[3_145_664], key);
        large.Length.ShouldBe(4_194_312);
        Action open = () => BitwardenEncString.Decrypt(large, key);
        open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
        var longest = BitwardenEncString.Encrypt(new byte[3_145_663], key);
        longest.Length.ShouldBe(4_194_292);
        BitwardenEncString.Decrypt(longest, key).Length.ShouldBe(3_145_663);
    }

    [Fact]
    public void A_value_without_the_type_prefix_is_refused_even_with_a_valid_mac()
    {
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var valid = BitwardenEncString.Encrypt("abc"u8, key);
        Action open = () => BitwardenEncString.Decrypt(valid[2..], key);
        open.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
        Action other = () => BitwardenEncString.Decrypt("0." + valid[2..], key);
        other.ShouldThrow<CryptographicException>().Message.ShouldBe(Refusal);
    }
}
