using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the entity tag that carries the numeric version of a record.</summary>
public sealed class VersionEntityTagTests
{
    [Theory]
    [InlineData(0L, "\"0\"")]
    [InlineData(42L, "\"42\"")]
    [InlineData(long.MaxValue, "\"9223372036854775807\"")]
    public void A_version_is_formatted_as_a_quoted_strong_entity_tag(long version, string expected)
    {
        // Act
        var tag = VersionEntityTag.Format(version);

        // Assert
        tag.ShouldBe(expected);
    }

    [Fact]
    public void A_negative_version_cannot_be_formatted()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => VersionEntityTag.Format(-1)));

        // Assert
        exception.ParamName.ShouldBe("version");
    }
}
