namespace SharedKernel.Results.Tests.Unit;

/// <summary>
/// Tests the field-rule failures of <see cref="InvalidField"/>: invalid results with the stable invalid code, one message on the field,
/// and the message as the detail.
/// </summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ResultCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class InvalidFieldTests
{
    [Fact]
    public void Required_names_the_field_when_no_label_is_given()
    {
        // Act
        var result = InvalidField.Required("Gender");

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        var error = result.ErrorDetails.ShouldNotBeNull();
        error.Code.ShouldBe(ResultErrorCodes.Invalid);
        error.Detail.ShouldBe("Gender is required.");
        result.ValidationErrors().ShouldHaveSingleItem().Key.ShouldBe("Gender");
        result.ValidationErrors()["Gender"].ShouldBe(["Gender is required."]);
    }

    [Fact]
    public void Required_uses_the_label_in_the_message_and_the_field_as_the_key()
    {
        // Act
        var result = InvalidField.Required("BirthDate", "Birth date");

        // Assert
        result.ValidationErrors()["BirthDate"].ShouldBe(["Birth date is required."]);
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe("Birth date is required.");
    }

    [Fact]
    public void Too_long_states_the_maximum_length()
    {
        // Act
        var result = InvalidField.TooLong("notes", 2000, "Notes");

        // Assert
        result.ValidationErrors()["notes"].ShouldBe(["Notes cannot exceed 2000 characters."]);
    }

    [Fact]
    public void Too_short_states_the_minimum_length()
    {
        // Act
        var result = InvalidField.TooShort("reason", 10, "Reason");

        // Assert
        result.ValidationErrors()["reason"].ShouldBe(["Reason must be at least 10 characters."]);
    }

    [Fact]
    public void Not_defined_rejects_an_undefined_selection()
    {
        // Act
        var result = InvalidField.NotDefined("BikeType");

        // Assert
        result.ValidationErrors()["BikeType"].ShouldBe(["BikeType must be a defined selection."]);
    }

    [Fact]
    public void Out_of_range_states_both_bounds_in_invariant_culture()
    {
        // Act
        var whole = InvalidField.OutOfRange("height", 50, 300, "Height (cm)");
        var fraction = InvalidField.OutOfRange("rate", 0.5m, 1.25m);

        // Assert
        whole.ValidationErrors()["height"].ShouldBe(["Height (cm) must be between 50 and 300."]);
        fraction.ValidationErrors()["rate"].ShouldBe(["rate must be between 0.5 and 1.25."]);
    }

    [Fact]
    public void A_failure_combines_with_other_validation_errors()
    {
        // Arrange
        var errors = new ValidationErrors();

        // Act
        errors.Add(InvalidField.Required("name", "Name"));
        errors.Add(InvalidField.TooLong("email", 128, "Email"));

        // Assert
        var fields = errors.ToResult().ValidationErrors();
        fields["name"].ShouldBe(["Name is required."]);
        fields["email"].ShouldBe(["Email cannot exceed 128 characters."]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void A_blank_field_is_rejected(string field)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => InvalidField.Required(field)));

        // Assert
        exception.ParamName.ShouldBe("field");
    }

    [Fact]
    public void A_null_field_is_rejected()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => InvalidField.TooLong(null!, 10)));

        // Assert
        exception.ParamName.ShouldBe("field");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void A_blank_label_is_rejected(string label)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => InvalidField.NotDefined("BikeType", label)));

        // Assert
        exception.ParamName.ShouldBe("label");
    }

    [Fact]
    public void Lengths_and_bounds_that_cannot_be_broken_are_rejected()
    {
        // Act
        var negativeMaximum = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => InvalidField.TooLong("name", -1)));
        var zeroMinimum = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => InvalidField.TooShort("name", 0)));
        var reversed = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => InvalidField.OutOfRange("age", 10, 1)));

        // Assert
        negativeMaximum.ParamName.ShouldBe("maxLength");
        zeroMinimum.ParamName.ShouldBe("minLength");
        reversed.ParamName.ShouldBe("maximum");
    }
}
