namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves BLAKE2b against the RFC 7693 vector and an independent implementation, and its argument and wiping rules.</summary>
public sealed class Blake2bTests
{
    [Fact]
    public void Matches_the_rfc_7693_appendix_a_vector()
    {
        // Act, Assert
        Convert.ToHexString(Blake2b.Hash("abc"u8, 64)).ShouldBe("BA80A53F981C4D0D6A2797B69F12F6E94C212F14685AC4B74B12BB6FDBFFA2D17D87C5392AAB792DC252D5DE4533CC9518D38AA8DBF1925AB92386EDD4009923");
    }

    [Fact]
    public void Hashes_the_empty_message_to_the_published_value()
    {
        // Act, Assert
        Convert.ToHexString(Blake2b.Hash([], 64)).ShouldBe("786A02F742015903C6C6FD852552D272912F4740E15847618A86E217F71F5419D25E1031AFEE585313896444934EB04B903A685B1448B755D56F701AFE9BE2CE");
    }

    [Fact]
    public void Matches_the_oracle_at_every_length_with_and_without_a_key()
    {
        // Act
        var cases = CryptographyVectors.Blake2bCases;

        // Assert
        cases.Select(static item => CryptographyVectors.Number(item, "length")).Distinct().Count().ShouldBe(64);
        cases.Select(static item => CryptographyVectors.Bytes(item, "key").Length).Distinct().Order().ToArray().ShouldBe([0, 1, 32, 64]);
        var wrong = cases.Where(static item => Convert.ToHexStringLower(Blake2b.Hash(CryptographyVectors.Bytes(item, "data"), CryptographyVectors.Number(item, "length"), CryptographyVectors.Bytes(item, "key")))
            != CryptographyVectors.Text(item, "digest")).ToList();
        wrong.ShouldBeEmpty();
    }

    [Fact]
    public void Streams_in_arbitrary_pieces_to_the_same_digest()
    {
        // Arrange
        var data = Enumerable.Range(0, 1000).Select(static i => (byte)(i * 7)).ToArray();
        using var pieces = new Blake2b(48, "key"u8);
        pieces.Update(data.AsSpan(0, 1));
        pieces.Update(data.AsSpan(1, 127));
        pieces.Update(data.AsSpan(128, 129));

        // Act
        pieces.Update(data.AsSpan(257));

        // Assert
        pieces.Finish().ShouldBe(Blake2b.Hash(data, 48, "key"u8));
    }

    [Fact]
    public void Refuses_digest_and_key_lengths_outside_the_specification()
    {
        // Act
        Action none = () => Blake2b.Hash([], 0);

        // Assert
        none.ShouldThrow<ArgumentOutOfRangeException>();
        Action large = () => Blake2b.Hash([], 65);
        large.ShouldThrow<ArgumentOutOfRangeException>();
        Action key = () => Blake2b.Hash([], 32, new byte[65]);
        key.ShouldThrow<ArgumentOutOfRangeException>();
        Blake2b.Hash([], 1).Length.ShouldBe(1);
        Blake2b.Hash([], 64, new byte[64]).Length.ShouldBe(64);
    }

    [Fact]
    public void Refuses_reuse_after_the_digest_is_finished()
    {
        // Arrange
        using var done = new Blake2b(32);
        done.Finish();

        // Act
        Action again = () => done.Finish();

        // Assert
        again.ShouldThrow<InvalidOperationException>();
        Action more = () => done.Update([1]);
        more.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void Disposing_overwrites_the_state_the_buffer_and_the_working_vectors()
    {
        // Arrange
        var hash = new Blake2b(64, "secret key"u8);

        // Act
        hash.Update(CryptographyVectors.Repeat(0x5a, 300));

        // Assert
        hash.IsWiped.ShouldBeFalse();
        hash.Dispose();
        hash.IsWiped.ShouldBeTrue();
    }
}
