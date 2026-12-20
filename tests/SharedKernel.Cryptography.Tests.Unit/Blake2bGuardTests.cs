namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves the argument checks of BLAKE2b at construction, the messages of its misuse errors, and that every working buffer takes part in the wiped state.</summary>
public sealed class Blake2bGuardTests
{
    private static readonly string[] Buffers = ["state", "buffer", "message", "work"];

    [Theory]
    [InlineData(0)]
    [InlineData(65)]
    public void A_digest_length_outside_one_to_sixty_four_is_refused_at_construction(int length)
    {
        // Act
        Action create = () => new Blake2b(length).Dispose();

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void The_longest_digest_and_the_longest_key_are_accepted_and_one_more_key_byte_is_refused()
    {
        // Arrange
        new Blake2b(64, new byte[64]).Dispose();

        // Act
        Action create = () => new Blake2b(1, new byte[65]).Dispose();

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Misuse_after_finishing_names_the_reason()
    {
        // Arrange
        using var hash = new Blake2b(32);
        hash.Finish();

        // Act
        Action update = () => hash.Update([1]);

        // Assert
        update.ShouldThrow<InvalidOperationException>().Message.ShouldBe("The hash is finished.");
        Action finish = () => hash.Finish();
        finish.ShouldThrow<InvalidOperationException>().Message.ShouldBe("The hash is finished.");
    }

    [Fact]
    public void Updating_with_nothing_changes_nothing_and_finishes()
    {
        // Arrange
        using var hash = new Blake2b(64);

        // Act
        hash.Update([]);

        // Assert
        Convert.ToHexString(hash.Finish()).ShouldBe(Convert.ToHexString(Blake2b.Hash([], 64)));
    }

    [Theory]
    [InlineData("state")]
    [InlineData("buffer")]
    [InlineData("message")]
    [InlineData("work")]
    public void A_single_buffer_that_still_holds_one_bit_keeps_the_hash_unwiped(string remaining)
    {
        // Arrange
        using var hash = new Blake2b(64);

        // Act
        foreach (var name in Buffers)
        {
            CryptographyTestHelpers.Fill(hash, name, name == remaining ? 1 : 0);
        }

        // Assert
        hash.IsWiped.ShouldBeFalse();
    }

    [Theory]
    [InlineData("state")]
    [InlineData("buffer")]
    [InlineData("message")]
    [InlineData("work")]
    public void A_single_buffer_that_is_wiped_while_the_others_are_not_keeps_the_hash_unwiped(string wiped)
    {
        // Arrange
        using var hash = new Blake2b(64);

        // Act
        foreach (var name in Buffers)
        {
            CryptographyTestHelpers.Fill(hash, name, name == wiped ? 0 : 1);
        }

        // Assert
        hash.IsWiped.ShouldBeFalse();
    }

    [Fact]
    public void Only_all_zero_buffers_count_as_wiped()
    {
        // Arrange
        using var hash = new Blake2b(64);

        // Act
        foreach (var name in Buffers)
        {
            CryptographyTestHelpers.Fill(hash, name, 0);
        }

        // Assert
        hash.IsWiped.ShouldBeTrue();
    }
}
