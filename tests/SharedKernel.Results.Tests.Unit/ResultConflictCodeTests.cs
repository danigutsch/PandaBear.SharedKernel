namespace SharedKernel.Results.Tests.Unit;

/// <summary>Tests that a conflict with a code of the application keeps its status and its code wherever its error travels.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ResultCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class ResultConflictCodeTests
{
    private const string Code = "already_created";
    private const string Detail = "The tour already exists.";

    [Fact]
    public void A_conflict_takes_the_code_of_the_application()
    {
        // Act
        var plain = Result.Conflict(Detail, Code);
        var valued = Result.Conflict<int>(Detail, Code);

        // Assert
        plain.Status.ShouldBe(ResultStatus.Conflict);
        valued.Status.ShouldBe(ResultStatus.Conflict);
        var error = plain.ErrorDetails.ShouldNotBeNull();
        error.Code.ShouldBe(Code);
        error.Detail.ShouldBe(Detail);
        error.Status.ShouldBe(ResultStatus.Conflict);
        valued.ErrorDetails.ShouldBe(error);
    }

    [Fact]
    public void A_conflict_without_a_code_has_the_generic_code()
    {
        // Act
        var error = Result.Conflict(Detail).ErrorDetails.ShouldNotBeNull();

        // Assert
        error.Code.ShouldBe(ResultErrorCodes.Conflict);
        error.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public void A_result_built_from_the_error_stays_a_conflict_with_its_code()
    {
        // Arrange
        var error = Result.Conflict(Detail, Code).ErrorDetails.ShouldNotBeNull();

        // Act
        var plain = Result.FromError(error);
        var valued = Result<int>.FromError(error);
        var ensured = Result.Ok(1).Ensure(static value => value > 1, error);

        // Assert
        plain.ShouldBe(Result.Conflict(Detail, Code));
        valued.ShouldBe(Result.Conflict<int>(Detail, Code));
        ensured.ShouldBe(Result.Conflict<int>(Detail, Code));
    }

    [Fact]
    public void A_converted_conflict_keeps_its_status_and_code()
    {
        // Act
        var converted = Result.Conflict<string>(Detail, Code).ConvertError<string, int>();

        // Assert
        converted.ShouldBe(Result.Conflict<int>(Detail, Code));
    }

    [Theory]
    [InlineData(ResultErrorCodes.Invalid)]
    [InlineData(ResultErrorCodes.NotFound)]
    [InlineData(ResultErrorCodes.Unauthorized)]
    [InlineData(ResultErrorCodes.Forbidden)]
    [InlineData(ResultErrorCodes.Error)]
    [InlineData(ResultErrorCodes.CriticalError)]
    [InlineData(ResultErrorCodes.Unavailable)]
    [InlineData(" ")]
    public void A_conflict_cannot_take_the_code_of_another_status(string code)
    {
        // Act
        Action plain = () => Result.Conflict(Detail, code);
        Action valued = () => Result.Conflict<int>(Detail, code);

        // Assert
        plain.ShouldThrow<ArgumentException>().ParamName.ShouldBe("code");
        valued.ShouldThrow<ArgumentException>().ParamName.ShouldBe("code");
    }

    [Fact]
    public void A_conflict_can_take_the_stale_version_code()
    {
        // Act
        var stale = Result.Conflict(Detail, ResultErrorCodes.ConcurrencyConflict);

        // Assert
        stale.ShouldBe(Result.FromError(new ResultError(Detail, ResultErrorCodes.ConcurrencyConflict)));
    }

    [Fact]
    public void Errors_with_the_same_code_and_another_status_are_not_equal()
    {
        // Arrange
        var conflict = Result.Conflict(Detail, Code).ErrorDetails.ShouldNotBeNull();

        // Act
        var failure = new ResultError(Detail, Code);

        // Assert
        failure.Status.ShouldBe(ResultStatus.Error);
        conflict.Equals(failure).ShouldBeFalse();
        conflict.GetHashCode().ShouldBe(Result.Conflict(Detail, Code).ErrorDetails!.GetHashCode());
    }
}
