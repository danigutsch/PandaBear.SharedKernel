namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Checks, with seeded random inputs, the properties that make a password hash a hash: determinism, length, and sensitivity to every input bit and parameter.</summary>
public sealed class Argon2idPropertyTests
{
    private static readonly byte[] Password = "pass-word"u8.ToArray();
    private static readonly byte[] Salt = "salt-bytes-16!!!"u8.ToArray();
    private static readonly byte[] Secret = "sec"u8.ToArray();
    private static readonly byte[] Data = "ad!"u8.ToArray();

    [Fact]
    public void The_same_input_always_gives_the_same_tag()
    {
        // Act, Assert
        CryptographyVectors.Tag(Password, Salt, 2, 64, 2, 32, Secret, Data).ShouldBe(CryptographyVectors.Tag(Password, Salt, 2, 64, 2, 32, Secret, Data));
    }

    [Fact]
    public void The_tag_has_exactly_the_requested_length()
    {
        // Act, Assert
        for (var length = 4; length <= 130; length++)
        {
            CryptographyVectors.Tag(Password, Salt, 1, 16, 1, length, [], []).Length.ShouldBe(length);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Flipping_any_single_bit_of_one_input_changes_the_tag(int input)
    {
        // Arrange
        var baseline = CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, Secret, Data);
        var buffers = new[] { Password, Salt, Secret, Data };
        var target = buffers[input];

        // Act
        for (var bit = 0; bit < target.Length * 8; bit++)
        {
            var copy = (byte[])target.Clone();
            copy[bit / 8] ^= (byte)(1 << (bit % 8));
            var changed = input switch
            {
                0 => CryptographyVectors.Tag(copy, Salt, 2, 32, 2, 32, Secret, Data),
                1 => CryptographyVectors.Tag(Password, copy, 2, 32, 2, 32, Secret, Data),
                2 => CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, copy, Data),
                _ => CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, Secret, copy),
            };
            changed.ShouldNotBe(baseline);
        }
    }

    [Fact]
    public void Changing_any_parameter_changes_the_tag()
    {
        // Arrange
        var baseline = CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, Secret, Data);

        // Act
        var variants = new[]
        {
            CryptographyVectors.Tag(Password, Salt, 3, 32, 2, 32, Secret, Data),
            CryptographyVectors.Tag(Password, Salt, 2, 40, 2, 32, Secret, Data),
            CryptographyVectors.Tag(Password, Salt, 2, 32, 1, 32, Secret, Data),
            CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 33, Secret, Data)[..32],
            CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, [], Data),
            CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, Secret, []),
            CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, Data, Secret),
        };

        // Assert
        foreach (var variant in variants)
        {
            variant.ShouldNotBe(baseline);
        }

        variants.Select(static tag => Convert.ToHexString(tag)).Distinct().Count().ShouldBe(variants.Length);
    }

    [Fact]
    public void Memory_is_rounded_down_to_a_multiple_of_four_times_the_lanes_but_still_bound_into_the_tag()
    {
        // Act, Assert
        // WHY: 35 KiB and 32 KiB use the same 32 blocks with two lanes, yet the requested size is part of the initial hash.
        CryptographyVectors.Tag(Password, Salt, 2, 35, 2, 32, [], []).ShouldNotBe(CryptographyVectors.Tag(Password, Salt, 2, 32, 2, 32, [], []));
    }

    [Fact]
    public void Random_inputs_of_random_shape_give_distinct_tags()
    {
        // Arrange
        var random = new Random(20261210);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Act, Assert
        for (var i = 0; i < 60; i++)
        {
            var password = random.GetItems(Enumerable.Range(0, 256).Select(static b => (byte)b).ToArray(), random.Next(0, 80));
            var salt = random.GetItems(Enumerable.Range(0, 256).Select(static b => (byte)b).ToArray(), random.Next(8, 40));
            var lanes = random.Next(1, 5);
            var memory = random.Next(8 * lanes, 200);
            var first = CryptographyVectors.Tag(password, salt, random.Next(1, 4), memory, lanes, random.Next(4, 100), [], []);
            seen.Add(Convert.ToHexString(first)).ShouldBeTrue();
        }
    }
}
