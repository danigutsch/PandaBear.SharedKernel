namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Proves Argon2id against the RFC 9106 vector and against tags that OpenSSL 3 computed.</summary>
public sealed class Argon2idVectorTests
{
    [Fact]
    public void Matches_the_rfc_9106_section_5_3_vector_with_secret_and_associated_data()
    {
        // Act
        var tag = Argon2idCalls.Derive(CryptographyVectors.Repeat(1, 32), CryptographyVectors.Repeat(2, 16), 3, 32, 4, 32, Argon2idLimits.Default, CryptographyVectors.Repeat(3, 8), CryptographyVectors.Repeat(4, 12));

        // Assert
        Convert.ToHexString(tag).ShouldBe("0D640DF58D78766C08C037A34A8B53C9D01EF0452D75B65EB52520E96B01E659");
    }

    [Fact]
    public void Matches_every_small_oracle_vector_across_lanes_passes_tag_lengths_and_boundaries()
    {
        // Arrange
        var cases = CryptographyVectors.SmallArgon2idCases;

        // Act
        var classes = cases.Select(static item => CryptographyVectors.Text(item, "tag_class")).ToHashSet(StringComparer.Ordinal);

        // Assert
        classes.ShouldContain("rfc9106");
        classes.ShouldContain("boundary");
        classes.ShouldContain("length");
        classes.ShouldContain("random");
        cases.Select(static item => CryptographyVectors.Number(item, "lanes")).Distinct().Order().ToArray().ShouldBe(Enumerable.Range(1, 16).ToArray());
        cases.Count(static item => CryptographyVectors.Number(item, "length") > 64).ShouldBeGreaterThan(5);
        cases.Count(static item => CryptographyVectors.Number(item, "length") < 64).ShouldBeGreaterThan(5);
        cases.Count(static item => CryptographyVectors.Number(item, "iterations") == 1).ShouldBeGreaterThan(3);
        cases.Count(static item => CryptographyVectors.Number(item, "iterations") > 1).ShouldBeGreaterThan(3);
        cases.Count(static item => CryptographyVectors.Number(item, "memory") % (4 * CryptographyVectors.Number(item, "lanes")) != 0).ShouldBeGreaterThan(5);
        CryptographyVectors.Mismatches(cases).ShouldBeEmpty();
    }

    [Fact]
    [Trait(TestTraitNames.CategoryName, CryptographyVectors.LargeCategory)]
    public void Matches_the_oracle_at_the_parameters_a_site_and_bitwarden_use()
    {
        // Arrange
        var cases = CryptographyVectors.LargeArgon2idCases;

        // Act
        var classes = cases.Select(static item => CryptographyVectors.Text(item, "tag_class")).ToHashSet(StringComparer.Ordinal);

        // Assert
        classes.ShouldContain("site");
        classes.ShouldContain("bitwarden-default");
        CryptographyVectors.Mismatches(cases).ShouldBeEmpty();
    }

    [Fact]
    public void Every_lane_count_up_to_sixteen_and_every_pass_count_up_to_ten_matches_the_oracle()
    {
        // Act
        var cases = CryptographyVectors.SmallArgon2idCases;

        // Assert
        for (var lanes = 9; lanes <= 16; lanes++)
        {
            cases.Count(item => CryptographyVectors.Number(item, "lanes") == lanes).ShouldBeGreaterThan(0);
        }

        for (var passes = 7; passes <= 10; passes++)
        {
            cases.Count(item => CryptographyVectors.Number(item, "iterations") == passes).ShouldBeGreaterThan(0);
        }

        cases.Count(static item => CryptographyVectors.Number(item, "memory") / (4 * CryptographyVectors.Number(item, "lanes")) > 128).ShouldBeGreaterThan(0);
        CryptographyVectors.Mismatches(cases).ShouldBeEmpty();
    }

    [Fact]
    public void The_variable_length_hash_matches_the_independent_implementation_up_to_and_beyond_64_bytes()
    {
        // Act
        var cases = CryptographyVectors.VariableLengthCases;

        // Assert
        cases.Select(static item => CryptographyVectors.Number(item, "length")).ShouldContain(129);
        foreach (var item in cases)
        {
            Convert.ToHexStringLower(Argon2id.VariableLengthHash(CryptographyVectors.Bytes(item, "input"), CryptographyVectors.Number(item, "length")))
                .ShouldBe(CryptographyVectors.Text(item, "output"));
        }
    }

    [Fact]
    public void The_variable_length_hash_refuses_a_length_outside_its_range()
    {
        // Act
        Action none = () => Argon2id.VariableLengthHash([], 0);

        // Assert
        none.ShouldThrow<ArgumentOutOfRangeException>();
        Action negative = () => Argon2id.VariableLengthHash([], -1);
        negative.ShouldThrow<ArgumentOutOfRangeException>();
        Action large = () => Argon2id.VariableLengthHash([], Argon2idLimits.MaximumTagLength + 1);
        large.ShouldThrow<ArgumentOutOfRangeException>();
        Argon2id.VariableLengthHash([], Argon2idLimits.MaximumTagLength).Length.ShouldBe(Argon2idLimits.MaximumTagLength);
        Argon2id.VariableLengthHash([], 1).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Concurrent_derivations_give_the_same_tag_because_no_state_is_shared()
    {
        // Arrange
        var expected = Argon2idCalls.Derive("password"u8, "somesalt"u8, 2, 64, 4, 32, Argon2idLimits.Default);

        // Act
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => Argon2idCalls.Derive("password"u8, "somesalt"u8, 2, 64, 4, 32, Argon2idLimits.Default), TestContext.Current.CancellationToken));

        // Assert
        foreach (var tag in await Task.WhenAll(tasks))
        {
            tag.ShouldBe(expected);
        }
    }
}
