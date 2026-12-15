namespace SharedKernel.InputNormalization.Tests.Unit;

/// <summary>Tests the bounded identifier rules shared by actor, subject and reference checks.</summary>
public sealed class BoundedIdentifierTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("actor-1")]
    [InlineData("auth0|6501f0")]
    [InlineData("Maria da Silva")]
    [InlineData("São Paulo 日本語 😀")]
    public void IsValid_accepts_readable_values(string value)
    {
        // Act
        var valid = BoundedIdentifier.IsValid(value, 64);

        // Assert
        valid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" actor")]
    [InlineData("actor ")]
    [InlineData("\u00A0actor")]
    [InlineData("actor\n")]
    [InlineData("act\tor")]
    [InlineData("act\0or")]
    [InlineData("act\u007For")]
    [InlineData("act\u0085or")]
    [InlineData("act\u2028or")]
    [InlineData("act\u2029or")]
    [InlineData("act\u202Eor")]
    [InlineData("act\u200For")]
    [InlineData("act\u2066or")]
    [InlineData("act\u200Bor")]
    [InlineData("act\uFEFFor")]
    [InlineData("act\u00ADor")]
    [InlineData("act\U000E0041or")]
    public void IsValid_rejects_empty_padded_hidden_and_malformed_values(string? value)
    {
        // Act
        var valid = BoundedIdentifier.IsValid(value, 64);

        // Assert
        valid.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_accepts_a_value_of_exactly_the_limit_and_rejects_one_more()
    {
        // Arrange
        var atLimit = new string('a', 128);
        var overLimit = new string('a', 129);

        // Act
        var accepted = BoundedIdentifier.IsValid(atLimit, 128);
        var rejected = BoundedIdentifier.IsValid(overLimit, 128);

        // Assert
        accepted.ShouldBeTrue();
        rejected.ShouldBeFalse();
    }

    [Fact]
    public void IsValid_takes_the_limit_as_a_parameter()
    {
        // Arrange
        var value = new string('a', 200);

        // Act
        var narrow = BoundedIdentifier.IsValid(value, 128);
        var wide = BoundedIdentifier.IsValid(value, 256);

        // Assert
        narrow.ShouldBeFalse();
        wide.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void IsValid_rejects_a_limit_that_is_not_positive(int maxLength)
    {
        // Arrange
        Func<object?> check = () => BoundedIdentifier.IsValid("a", maxLength);

        // Act
        var exception = check.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("maxLength");
    }

    [Fact]
    public void IsValid_rejects_unpaired_surrogates()
    {
        // Arrange
        var lowSurrogate = new string(['a', '\uD800', 'b']);
        var highSurrogate = new string(['a', '\uDC00', 'b']);

        // Act
        var lowValid = BoundedIdentifier.IsValid(lowSurrogate, 64);
        var highValid = BoundedIdentifier.IsValid(highSurrogate, 64);

        // Assert
        lowValid.ShouldBeFalse("the value is not well-formed UTF-16");
        highValid.ShouldBeFalse("the value is not well-formed UTF-16");
    }

    [Fact]
    public void Require_accepts_a_valid_value()
    {
        // Act
        var exception = Record.Exception(() => BoundedIdentifier.Require("actor-1", 64, "actorId"));

        // Assert
        exception.ShouldBeNull();
    }

    [Fact]
    public void Require_names_the_parameter_and_never_repeats_the_value()
    {
        // Arrange
        Action require = () => BoundedIdentifier.Require("secret\u202E", 64, "actorId");

        // Act
        var exception = require.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("actorId");
        exception.Message.ShouldNotContain("secret", StringComparison.Ordinal);
        exception.Message.ShouldContain("1 to 64", StringComparison.Ordinal);
    }
}
