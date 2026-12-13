using SharedKernel.Results;

namespace SharedKernel.BuildingBlocks.Tests.Unit;

/// <summary>
/// Tests the syntax, prefix and check digit of US bank routing numbers.
/// </summary>
[Trait(Testing.TestTraitNames.ScopeName, "unit")]
[Trait(Testing.TestTraitNames.CapabilityName, "PaymentIdentifiers")]
public sealed class UsRoutingNumberTests
{
    [Theory]
    [InlineData("011000015")]
    [InlineData("021000021")]
    [InlineData("026009593")]
    [InlineData("121000248")]
    [InlineData("322271627")]
    public void Creates_a_routing_number_with_an_account_prefix_and_its_check_digit(string value)
    {
        // Act
        var result = UsRoutingNumber.Create(value);

        // Assert
        result.ShouldBeSuccess();
        result.Value.Value.ShouldBe(value);
    }

    [Theory]
    [InlineData("010000003")]
    [InlineData("120000003")]
    [InlineData("210000007")]
    [InlineData("320000007")]
    [InlineData("610000005")]
    [InlineData("720000005")]
    public void Accepts_the_first_and_last_prefix_of_every_range(string value)
    {
        // Act
        var result = UsRoutingNumber.Create(value);

        // Assert
        result.ShouldBeSuccess();
    }

    [Theory]
    [InlineData("000000000")]
    [InlineData("130000006")]
    [InlineData("200000004")]
    [InlineData("330000000")]
    [InlineData("600000002")]
    [InlineData("730000008")]
    [InlineData("800000006")]
    public void Rejects_a_prefix_no_account_uses_although_the_check_digit_matches(string value)
    {
        // Act
        var result = UsRoutingNumber.Create(value);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("02100002")]
    [InlineData("0210000210")]
    [InlineData("021000022")]
    [InlineData("012000021")]
    [InlineData("02100002A")]
    [InlineData("021 000 021")]
    [InlineData("021000021\n")]
    [InlineData("０21000021")]
    public void Rejects_missing_mistyped_or_formatted_candidates(string? value)
    {
        // Act
        var result = UsRoutingNumber.Create(value);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().Keys.ShouldBe(["routingNumber"]);
    }

    [Fact]
    public void Restores_a_stored_number_without_validating_it()
    {
        // Act
        var restored = UsRoutingNumber.Restore(" 800000006 ");

        // Assert
        restored.Value.ShouldBe("800000006");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Refuses_to_restore_blank_text(string value)
    {
        // Act
        var restore = () => UsRoutingNumber.Restore(value);

        // Assert
        restore.ShouldThrow<ArgumentException>();
    }
}
