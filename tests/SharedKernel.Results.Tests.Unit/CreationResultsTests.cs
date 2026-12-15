namespace SharedKernel.Results.Tests.Unit;

/// <summary>Tests the error that a repeated create with a caller-sent identifier returns.</summary>
public sealed class CreationResultsTests
{
    [Fact]
    public void AlreadyCreated_is_a_conflict_with_a_code_of_its_own()
    {
        // Act
        var result = CreationResults.AlreadyCreated();

        // Assert
        var error = result.ShouldBeFailure(ResultStatus.Conflict, ResultErrorCodes.AlreadyCreated);
        error.Detail.ShouldBe(CreationResults.AlreadyCreatedMessage);
        ResultErrorCodes.AlreadyCreated.ShouldBe("already_created", "clients read this code from the problem body");
    }

    [Fact]
    public void AlreadyCreated_of_a_value_has_the_same_status_code_and_detail()
    {
        // Act
        var result = CreationResults.AlreadyCreated<Guid>();

        // Assert
        var error = result.ErrorDetails.ShouldNotBeNull();
        result.Status.ShouldBe(ResultStatus.Conflict);
        error.Code.ShouldBe(ResultErrorCodes.AlreadyCreated);
        error.Detail.ShouldBe(CreationResults.AlreadyCreatedMessage);
    }

    [Fact]
    public void AlreadyCreated_converts_to_the_value_shape_without_losing_the_code()
    {
        // Act
        var converted = CreationResults.AlreadyCreated().ConvertError<Guid>();

        // Assert
        converted.ShouldBe(CreationResults.AlreadyCreated<Guid>());
    }

    [Fact]
    public void A_failure_built_from_the_code_has_the_conflict_status()
    {
        // Arrange
        var error = new ResultError("Repeat.", ResultErrorCodes.AlreadyCreated);

        // Act
        var result = Result.FromError(error);

        // Assert
        result.Status.ShouldBe(ResultStatus.Conflict);
    }
}
