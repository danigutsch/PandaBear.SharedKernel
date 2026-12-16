using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests the content address and the route of a Branding logo.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.LogoCapability)]
public sealed class BrandingLogoTests
{
    [Fact]
    public void FromEncodedBytes_addresses_the_bytes_by_their_sha256()
    {
        // Arrange
        byte[] bytes = [1, 2, 3];

        // Act
        var logo = BrandingLogo.FromEncodedBytes(bytes);

        // Assert
        logo.Sha256.ShouldBe(BrandingEventFactory.Sha256(bytes));
        logo.ContentType.ShouldBe("image/webp");
    }

    [Fact]
    public void FromStoredBytes_restores_a_consistent_logo_only()
    {
        // Arrange
        byte[] bytes = [1, 2, 3];
        var sha256 = BrandingEventFactory.Sha256(bytes);

        // Act
        var restored = BrandingLogo.FromStoredBytes(sha256, "image/webp", bytes);
        var wrongHash = BrandingLogo.FromStoredBytes(new string('0', 64), "image/webp", bytes);
        var wrongType = BrandingLogo.FromStoredBytes(sha256, "image/png", bytes);

        // Assert
        restored.ShouldNotBeNull().Sha256.ShouldBe(sha256);
        wrongHash.ShouldBeNull();
        wrongType.ShouldBeNull();
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef", false)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    public void IsContentAddress_accepts_only_lowercase_hex_sha256(string? value, bool expected)
    {
        // Arrange & Act
        var actual = BrandingLogoPath.IsContentAddress(value);

        // Assert
        actual.ShouldBe(expected);
    }

    [Fact]
    public void For_builds_the_public_root_relative_URL()
    {
        // Arrange
        var sha256 = new string('a', 64);

        // Act
        var path = BrandingLogoPath.For(sha256);

        // Assert
        path.ShouldBe($"/api/v1/public/branding/logo/{sha256}");
    }

    [Fact]
    public void Format_builds_a_quoted_strong_entity_tag()
    {
        // Arrange
        var epoch = Guid.Parse("11111111-1111-7111-8111-111111111111");

        // Act
        var tag = BrandingEntityTags.Format(epoch, 7);

        // Assert
        tag.ShouldBe("\"11111111111171118111111111111111:7\"");
    }
}
