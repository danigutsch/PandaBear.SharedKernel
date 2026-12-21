namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the profile identifiers against RFC 9562 and against fixed values that were computed independently.</summary>
public sealed class NameBasedUuidTests
{
    [Theory]
    [InlineData("www.example.com", "2ED6657D-E927-568B-95E1-2665A8AEA6A2")]
    [InlineData("test.alpha.dav.ada", "F15D53A1-E179-5309-8641-BEA5144EE75E")]
    [InlineData("a", "4F3F2898-69E3-5A0D-820A-C4E87987DBCE")]
    public void An_identifier_is_the_upper_case_uuid_version_five_in_the_dns_namespace(string name, string expected)
    {
        // Act, Assert
        NameBasedUuid.Create(name).ShouldBe(expected);
    }

    [Theory]
    [InlineData("", "DA39A3EE5E6B4B0D3255BFEF95601890AFD80709")]
    [InlineData("abc", "A9993E364706816ABA3E25717850C26C9CD0D89D")]
    [InlineData("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq", "84983E441C3BD26EBAAE4AA1F95129E5E54670F1")]
    [InlineData("The quick brown fox jumps over the lazy dog", "2FD4E1C67A2D28FCED849EE1BB76E7391B93EB12")]
    public void The_managed_digest_matches_the_published_vectors(string text, string expected)
    {
        // Act, Assert
        Convert.ToHexString(ManagedSha1.Hash(System.Text.Encoding.ASCII.GetBytes(text))).ShouldBe(expected);
    }

    [Fact]
    public void A_message_that_fills_a_block_exactly_is_padded_into_a_second_block()
    {
        // Act, Assert
        Convert.ToHexString(ManagedSha1.Hash(new string('a', 64).Select(static c => (byte)c).ToArray())).ShouldBe("0098BA824B5C16427BD7A1122A5A442A25EC644D");
    }
}
