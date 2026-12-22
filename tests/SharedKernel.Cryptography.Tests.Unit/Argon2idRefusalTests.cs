namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves that Argon2id refuses every parameter outside the RFC or the declared limits, exactly at the boundary, before it allocates.</summary>
public sealed class Argon2idRefusalTests
{
    private static readonly Argon2idLimits Small = new(64, 5, 3);

    [Theory]
    [InlineData(1, 8, true)]
    [InlineData(1, 7, false)]
    [InlineData(3, 24, true)]
    [InlineData(3, 23, false)]
    [InlineData(3, 64, true)]
    [InlineData(3, 65, false)]
    [InlineData(0, 64, false)]
    [InlineData(4, 64, false)]
    public void Lanes_and_memory_are_accepted_exactly_inside_the_range(int lanes, int memory, bool accepted)
    {
        // Act, Assert
        CryptographyVectors.Accepts(lanes, 1, memory, 8, 32, Small).ShouldBe(accepted);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(6, false)]
    [InlineData(-1, false)]
    public void Passes_are_accepted_exactly_inside_the_range(int iterations, bool accepted)
    {
        // Act, Assert
        CryptographyVectors.Accepts(1, iterations, 16, 8, 32, Small).ShouldBe(accepted);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(3, false)]
    [InlineData(0, false)]
    [InlineData(1024, true)]
    [InlineData(1025, false)]
    public void Tag_lengths_are_accepted_exactly_inside_the_range(int tagLength, bool accepted)
    {
        // Act, Assert
        CryptographyVectors.Accepts(1, 1, 16, 8, tagLength, Small).ShouldBe(accepted);
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(7, false)]
    [InlineData(0, false)]
    [InlineData(100, true)]
    public void Salts_shorter_than_eight_bytes_are_refused(int saltLength, bool accepted)
    {
        // Act, Assert
        CryptographyVectors.Accepts(1, 1, 16, saltLength, 32, Small).ShouldBe(accepted);
    }

    [Fact]
    public void A_memory_request_beyond_the_ceiling_allocates_nothing()
    {
        // Arrange
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Act
        Action derive = () => Argon2idCalls.Derive("password"u8, new byte[16], 3, 65_536, 4, 32, new Argon2idLimits(32_768, 10, 16));

        // Assert
        derive.ShouldThrow<ArgumentOutOfRangeException>();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        allocated.ShouldBeLessThan(100_000);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(2_000_000_000)]
    [InlineData(1_048_577)]
    public void The_default_limits_refuse_more_than_one_gibibyte_without_allocating(int memory)
    {
        // Act
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Assert
        CryptographyVectors.Accepts(1, 1, memory, 16, 32, Argon2idLimits.Default).ShouldBeFalse();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        allocated.ShouldBeLessThan(100_000);
    }

    [Fact]
    public void The_published_limits_name_the_documented_bounds()
    {
        // Act, Assert
        Argon2idLimits.Default.ShouldBe(new Argon2idLimits(1_048_576, 100, 64));
        Argon2idLimits.Bitwarden.ShouldBe(new Argon2idLimits(1_048_576, 10, 16));
        Argon2idLimits.MaximumTagLength.ShouldBe(1024);
        Argon2idLimits.MinimumSaltLength.ShouldBe(8);
        Argon2idLimits.MaximumInputLength.ShouldBe(1_048_576);
    }

    [Fact]
    public void Inputs_are_accepted_up_to_exactly_the_maximum_and_refused_beyond()
    {
        // Arrange
        var exact = new byte[Argon2idLimits.MaximumInputLength];
        var over = new byte[Argon2idLimits.MaximumInputLength + 1];

        // Act, Assert
        Argon2idCalls.Derive(exact, new byte[16], 1, 8, 1, 32, Argon2idLimits.Default, exact, exact).Length.ShouldBe(32);
        Action password = () => Argon2idCalls.Derive(over, new byte[16], 1, 8, 1, 32, Argon2idLimits.Default);
        password.ShouldThrow<ArgumentOutOfRangeException>();
        Action salt = () => Argon2idCalls.Derive([], over, 1, 8, 1, 32, Argon2idLimits.Default);
        salt.ShouldThrow<ArgumentOutOfRangeException>();
        Action secret = () => Argon2idCalls.Derive([], new byte[16], 1, 8, 1, 32, Argon2idLimits.Default, over);
        secret.ShouldThrow<ArgumentOutOfRangeException>();
        Action data = () => Argon2idCalls.Derive([], new byte[16], 1, 8, 1, 32, Argon2idLimits.Default, [], over);
        data.ShouldThrow<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void The_refusal_message_never_contains_the_password_or_salt()
    {
        // Arrange
        Action derive = () => Argon2idCalls.Derive("hunter2-password"u8, "sensitive-salt-bytes"u8, 0, 64, 1, 32, Argon2idLimits.Default);

        // Act
        var failure = derive.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        failure.Message.ShouldNotContain("hunter2", StringComparison.Ordinal);
        failure.Message.ShouldNotContain("sensitive", StringComparison.Ordinal);
    }

    [Fact]
    public void Every_working_buffer_holds_only_zeros_when_it_is_released()
    {
        // Act
        var recorded = CryptographyTestHelpers.RecordWipes(static () => Argon2idCalls.Derive("pa55word"u8, "somesalt"u8, 2, 64, 2, 32, Argon2idLimits.Default, "secret"u8, "data"u8));

        // Assert
        recorded.Count(static item => !item.Zero).ShouldBe(0);
        var wiped = recorded.Select(static item => (item.Kind, item.Length)).ToList();

        // WHY: Memory, the initial hash and its digest, the first-block buffer, the XOR of the last blocks with its byte form, the three fill buffers, the tag digest and the H' links.
        wiped.Count(static item => item == (typeof(ulong[]), 64 * 128)).ShouldBe(1);
        wiped.Count(static item => item == (typeof(byte[]), 72)).ShouldBe(1);
        wiped.Count(static item => item == (typeof(byte[]), 1024)).ShouldBe(2);
        wiped.Count(static item => item == (typeof(ulong[]), 128)).ShouldBe(4);
        wiped.Count(static item => item == (typeof(byte[]), 32)).ShouldBe(1);
        wiped.Count(static item => item == (typeof(byte[]), 64)).ShouldBe((4 * 31) + 1);
        wiped.Count.ShouldBe(1 + 1 + 2 + 4 + 1 + (4 * 31) + 1);
    }

    [Fact]
    public void A_refusal_happens_before_any_working_buffer_exists()
    {
        // Act
        var recorded = CryptographyTestHelpers.RecordWipes(static () =>
        {
            Action tooLong = () => Argon2idCalls.Derive("pw"u8, "somesalt"u8, 1, 1024, 1, Argon2idLimits.MaximumTagLength + 1, Argon2idLimits.Default);
            tooLong.ShouldThrow<ArgumentOutOfRangeException>();
        });

        // Assert
        recorded.Count.ShouldBe(0);
    }

    [Fact]
    public void A_tag_longer_than_the_limit_is_refused_and_the_longest_is_accepted()
    {
        // Act
        Action tooLong = () => Argon2idCalls.Derive("pw"u8, "somesalt"u8, 1, 8, 1, Argon2idLimits.MaximumTagLength + 1, Argon2idLimits.Default);

        // Assert
        tooLong.ShouldThrow<ArgumentOutOfRangeException>();
        Argon2idCalls.Derive("pw"u8, "somesalt"u8, 1, 8, 1, Argon2idLimits.MaximumTagLength, Argon2idLimits.Default).Length.ShouldBe(Argon2idLimits.MaximumTagLength);
    }

    [Fact]
    public void A_block_count_that_overflows_is_refused_before_any_allocation()
    {
        // Arrange
        var huge = new Argon2idLimits(int.MaxValue, 1, 1);

        // Act
        Action derive = () => Argon2idCalls.Derive("pw"u8, "somesalt"u8, 1, 1 << 25, 1, 32, huge);

        // Assert
        derive.ShouldThrow<OverflowException>();
    }

    [Fact]
    public void A_decrypted_text_that_is_not_utf8_is_refused_and_a_valid_one_is_returned_unchanged()
    {
        // Arrange
        using var key = new BitwardenKey(CryptographyVectors.Repeat(7, 64));
        var invalid = BitwardenEncString.Encrypt([0xC3, 0x28], key);

        // Act
        Action open = () => BitwardenEncString.DecryptText(invalid, key);

        // Assert
        open.ShouldThrow<System.Security.Cryptography.CryptographicException>();
        BitwardenEncString.DecryptText(BitwardenEncString.Encrypt("héllo"u8, key), key).ShouldBe("héllo");
    }
}
