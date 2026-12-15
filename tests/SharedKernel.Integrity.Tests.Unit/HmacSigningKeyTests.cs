using System.Security.Cryptography;

namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>Tests HMAC signing keys and the key ring.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.IntegrityCapability)]
public sealed class HmacSigningKeyTests
{
    [Fact]
    public void A_valid_identifier_and_material_create_a_key()
    {
        // Act
        var created = HmacSigningKey.TryCreate("2026-12.a_b", TestSigningKeys.Material, out var key);

        // Assert
        created.ShouldBeTrue();
        key.ShouldNotBeNull().KeyId.ShouldBe("2026-12.a_b");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("café")]
    [InlineData("semi;colon")]
    public void An_invalid_identifier_creates_no_key(string? keyId)
    {
        // Act
        var created = HmacSigningKey.TryCreate(keyId, TestSigningKeys.Material, out var key);

        // Assert
        created.ShouldBeFalse();
        key.ShouldBeNull();
    }

    [Fact]
    public void An_identifier_longer_than_the_limit_creates_no_key()
    {
        // Act
        var created = HmacSigningKey.TryCreate(new string('a', HmacSigningKey.MaxKeyIdLength + 1), TestSigningKeys.Material, out _);
        var atLimit = HmacSigningKey.TryCreate(new string('a', HmacSigningKey.MaxKeyIdLength), TestSigningKeys.Material, out _);

        // Assert
        created.ShouldBeFalse();
        atLimit.ShouldBeTrue();
    }

    [Fact]
    public void Material_shorter_than_the_minimum_creates_no_key()
    {
        // Act
        var created = HmacSigningKey.TryCreate("k", TestSigningKeys.Material.AsSpan(0, HmacSigningKey.MinKeyBytes - 1), out var key);

        // Assert
        created.ShouldBeFalse();
        key.ShouldBeNull();
    }

    [Fact]
    public void The_text_of_a_key_names_the_identifier_and_never_the_material()
    {
        // Arrange
        HmacSigningKey.TryCreate("k1", TestSigningKeys.Material, out var key);

        // Act
        var text = key!.ToString();

        // Assert
        text.ShouldBe("HmacSigningKey k1 [redacted]");
        text.ToUpperInvariant().ShouldNotContain(Convert.ToHexString(TestSigningKeys.Material), StringComparison.Ordinal);
        text.ShouldNotContain(Convert.ToBase64String(TestSigningKeys.Material), StringComparison.Ordinal);
    }

    [Fact]
    public void The_key_copies_its_material()
    {
        // Arrange
        var material = (byte[])TestSigningKeys.Material.Clone();
        HmacSigningKey.TryCreate("k1", material, out var key);
        var expected = TestSigningKeys.Sign(key!, "content");

        // Act
        material.AsSpan().Clear();
        var after = TestSigningKeys.Sign(key!, "content");

        // Assert
        after.ShouldBe(expected);
    }

    [Fact]
    public void The_tag_is_hmac_sha256_over_the_framed_fields()
    {
        // Arrange
        HmacSigningKey.TryCreate("k1", TestSigningKeys.Material, out var key);
        byte[] framing = [1, 0, 0, 0, 2, (byte)'k', (byte)'1'];
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(TestSigningKeys.Material, framing));

        // Act
        using var signer = FramedHash.HmacSha256(key!);
        var tag = signer.Append("k1").FinishHex();

        // Assert
        tag.ShouldBe(expected);
    }

    [Fact]
    public void Another_key_does_not_verify_the_tag()
    {
        // Arrange
        HmacSigningKey.TryCreate("k1", TestSigningKeys.Material, out var key);
        HmacSigningKey.TryCreate("k1", TestSigningKeys.Material.Reverse().ToArray(), out var other);
        var tag = TestSigningKeys.Sign(key!, "content");

        // Act
        using var verifier = FramedHash.HmacSha256(other!);
        var authentic = verifier.Append("content").MatchesHex(tag);

        // Assert
        authentic.ShouldBeFalse();
    }

    [Fact]
    public void A_ring_finds_the_current_and_the_verification_only_keys()
    {
        // Arrange
        var current = TestSigningKeys.Create("new");
        var previous = TestSigningKeys.Create("old");

        // Act
        var created = HmacKeyRing.TryCreate(current, [previous], out var ring);

        // Assert
        created.ShouldBeTrue();
        ring!.Current.ShouldBeSameAs(current);
        ring.Find("new").ShouldBeSameAs(current);
        ring.Find("old").ShouldBeSameAs(previous);
        ring.Find("missing").ShouldBeNull();
        ring.Find(null).ShouldBeNull();
    }

    [Fact]
    public void A_ring_refuses_a_repeated_identifier()
    {
        // Act
        var repeatedCurrent = HmacKeyRing.TryCreate(TestSigningKeys.Create("a"), [TestSigningKeys.Create("a")], out var first);
        var repeatedOther = HmacKeyRing.TryCreate(TestSigningKeys.Create("a"), [TestSigningKeys.Create("b"), TestSigningKeys.Create("b")], out var second);

        // Assert
        repeatedCurrent.ShouldBeFalse();
        first.ShouldBeNull();
        repeatedOther.ShouldBeFalse();
        second.ShouldBeNull();
    }

    [Fact]
    public void A_ring_refuses_a_missing_key()
    {
        // Act
        var withNullKey = HmacKeyRing.TryCreate(TestSigningKeys.Create("a"), [null!], out var ring);
        Action noCurrent = () => HmacKeyRing.TryCreate(null!, [], out _);
        Action noOthers = () => HmacKeyRing.TryCreate(TestSigningKeys.Create("a"), null!, out _);

        // Assert
        withNullKey.ShouldBeFalse();
        ring.ShouldBeNull();
        noCurrent.ShouldThrow<ArgumentNullException>();
        noOthers.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void The_text_of_a_ring_names_the_current_key_and_never_material()
    {
        // Arrange
        HmacKeyRing.TryCreate(TestSigningKeys.Create("new"), [TestSigningKeys.Create("old")], out var ring);

        // Act
        var text = ring!.ToString();

        // Assert
        text.ShouldBe("HmacKeyRing 2 keys, current new [redacted]");
    }
}
