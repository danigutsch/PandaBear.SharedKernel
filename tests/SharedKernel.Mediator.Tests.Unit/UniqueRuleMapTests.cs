using SharedKernel.Results;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Tests the validation of <see cref="UniqueRuleMap"/>.</summary>
public sealed class UniqueRuleMapTests
{
    [Fact]
    public void Mapping_returns_the_same_map_for_chaining()
    {
        // Arrange
        var map = new UniqueRuleMap();

        // Act
        var returned = map.AddFieldError("a", "email", "taken").AddFieldError("b", "code", "taken");

        // Assert
        returned.ShouldBeSameAs(map);
    }

    [Theory]
    [InlineData("", "f", "m")]
    [InlineData(" ", "f", "m")]
    [InlineData("r", " ", "m")]
    [InlineData("r", "f", "")]
    [InlineData("r", "f", "  ")]
    public void A_blank_argument_is_rejected(string rule, string field, string message)
    {
        // Arrange
        var map = new UniqueRuleMap();

        // Act
        Action act = () => map.AddFieldError(rule, field, message);

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_null_argument_is_rejected(int position)
    {
        // Arrange
        var map = new UniqueRuleMap();

        // Act
        Action act = () => map.AddFieldError(position == 0 ? null! : "r", position == 1 ? null! : "f", position == 2 ? null! : "m");

        // Assert
        act.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void A_duplicate_rule_is_rejected()
    {
        // Arrange
        var map = new UniqueRuleMap().AddFieldError("r", "email", "taken");

        // Act
        Action act = () => map.AddFieldError("r", "other", "other message");

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void Rules_are_compared_case_sensitively()
    {
        // Arrange
        var map = new UniqueRuleMap().AddFieldError("Rule", "email", "taken");

        // Act
        var returned = map.AddFieldError("rule", "email", "taken");

        // Assert
        returned.ShouldBeSameAs(map);
    }

    [Theory]
    [InlineData("", "already_created", "m")]
    [InlineData("r", " ", "m")]
    [InlineData("r", "already_created", "")]
    [InlineData("r", ResultErrorCodes.NotFound, "m")]
    [InlineData("r", ResultErrorCodes.Invalid, "m")]
    public void A_conflict_with_a_blank_argument_or_the_code_of_another_status_is_rejected(string rule, string code, string message)
    {
        // Arrange
        var map = new UniqueRuleMap();

        // Act
        Action act = () => map.AddConflict(rule, code, message);

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_rule_cannot_be_both_a_field_error_and_a_conflict()
    {
        // Arrange
        var map = new UniqueRuleMap().AddFieldError("r", "email", "taken");

        // Act
        Action act = () => map.AddConflict("r", "already_created", "It exists.");

        // Assert
        act.ShouldThrow<ArgumentException>();
    }
}
