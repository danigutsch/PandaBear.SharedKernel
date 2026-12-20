namespace SharedKernel.Results.Tests.Unit;

/// <summary>
/// Tests that Result and Result&lt;T&gt; satisfy the shared <see cref="IResultLike{TSelf}"/> contract generically.
/// </summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ResultCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class ResultContractTests
{
    [Fact]
    public void Builds_invalid_with_field_for_result()
    {
        // Act
        var result = ResultContractTestsHelpers.InvalidWithField<Result>();

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.TryGetError(out var error).ShouldBeTrue();
        error!.ValidationErrors!["name"].ShouldBe(["required"]);
    }

    [Fact]
    public void Builds_invalid_with_field_for_result_of_t()
    {
        // Act
        var result = ResultContractTestsHelpers.InvalidWithField<Result<int>>();

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.TryGetError(out var error).ShouldBeTrue();
        error!.ValidationErrors!["name"].ShouldBe(["required"]);
    }

    [Fact]
    public void Builds_invalid_with_dictionary_for_both_shapes()
    {
        // Arrange
        var errors = new Dictionary<string, string[]> { ["a"] = ["x"] };

        // Act, Assert
        ResultContractTestsHelpers.InvalidFromDictionary<Result>(errors).ErrorDetails!.ValidationErrors!["a"].ShouldBe(["x"]);
        ResultContractTestsHelpers.InvalidFromDictionary<Result<string>>(errors).ErrorDetails!.ValidationErrors!["a"].ShouldBe(["x"]);
    }

    [Fact]
    public void Builds_not_found_and_conflict_for_both_shapes()
    {
        // Act, Assert
        ResultContractTestsHelpers.NotFound<Result>("gone").Status.ShouldBe(ResultStatus.NotFound);
        ResultContractTestsHelpers.NotFound<Result<int>>("gone").Status.ShouldBe(ResultStatus.NotFound);
        ResultContractTestsHelpers.Conflict<Result>("clash").Status.ShouldBe(ResultStatus.Conflict);
        ResultContractTestsHelpers.Conflict<Result<int>>("clash").Status.ShouldBe(ResultStatus.Conflict);
    }

    [Theory]
    [InlineData(ResultErrorCodes.Invalid, ResultStatus.Invalid)]
    [InlineData(ResultErrorCodes.NotFound, ResultStatus.NotFound)]
    [InlineData(ResultErrorCodes.Unauthorized, ResultStatus.Unauthorized)]
    [InlineData(ResultErrorCodes.Forbidden, ResultStatus.Forbidden)]
    [InlineData(ResultErrorCodes.Conflict, ResultStatus.Conflict)]
    [InlineData(ResultErrorCodes.ConcurrencyConflict, ResultStatus.Conflict)]
    [InlineData(ResultErrorCodes.AlreadyCreated, ResultStatus.Conflict)]
    [InlineData(ResultErrorCodes.Unavailable, ResultStatus.Unavailable)]
    [InlineData(ResultErrorCodes.Error, ResultStatus.Error)]
    [InlineData(ResultErrorCodes.CriticalError, ResultStatus.CriticalError)]
    [InlineData("custom.code", ResultStatus.Error)]
    public void Builds_failure_from_existing_error_with_mapped_status(string code, ResultStatus expected)
    {
        // Arrange
        var validation = code == ResultErrorCodes.Invalid
            ? new Dictionary<string, string[]> { ["f"] = ["m"] }
            : null;
        var error = new ResultError("detail", code, validation);

        var plain = Result.FromError(error);

        // Act
        var generic = Result<int>.FromError(error);

        // Assert
        plain.Status.ShouldBe(expected);
        plain.ErrorDetails.ShouldBe(error);
        generic.Status.ShouldBe(expected);
        generic.ErrorDetails.ShouldBe(error);
    }

    [Fact]
    public void Rejects_invalid_error_without_field_details()
    {
        // Arrange
        var error = new ResultError("detail", ResultErrorCodes.Invalid);

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => Result.FromError(error))).ParamName.ShouldBe("resultError");
        ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => Result<int>.FromError(error))).ParamName.ShouldBe("resultError");
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => Result.FromError(null!))).ParamName.ShouldBe("resultError");
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => Result<int>.FromError(null!))).ParamName.ShouldBe("resultError");
    }

    [Fact]
    public void Ensure_keeps_error_parameter_name_for_invalid_error_without_field_details()
    {
        // Arrange
        var error = new ResultError("detail", ResultErrorCodes.Invalid);

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => Result.Ok(1).Ensure(static _ => false, error))).ParamName.ShouldBe("error");
    }

    [Fact]
    public void Rejects_empty_validation_dictionary_through_the_interface()
    {
        // Arrange
        var empty = new Dictionary<string, string[]>();

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => ResultContractTestsHelpers.InvalidFromDictionary<Result>(empty)));
        ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => ResultContractTestsHelpers.InvalidFromDictionary<Result<int>>(empty)));
    }

    [Fact]
    public void Builds_every_status_factory_through_the_interface()
    {
        // Act, Assert
        ResultContractTestsHelpers.FactoryStatuses<Result>().ShouldBe(ResultContractTestsHelpers.ExpectedFactoryStatuses);
        ResultContractTestsHelpers.FactoryStatuses<Result<int>>().ShouldBe(ResultContractTestsHelpers.ExpectedFactoryStatuses);
    }

    [Fact]
    public void Default_results_are_uninitialized_through_the_interface()
    {
        // Act, Assert
        ResultContractTestsHelpers.DefaultState<Result>().ShouldBe("Unknown:False:False");
        ResultContractTestsHelpers.DefaultState<Result<int>>().ShouldBe("Unknown:False:False");
    }

    [Fact]
    public void Reads_failure_state_generically()
    {
        // Act, Assert
        ResultContractTestsHelpers.Describe(Result.Ok()).ShouldBe("success");
        ResultContractTestsHelpers.Describe(Result.Ok(1)).ShouldBe("success");
        ResultContractTestsHelpers.Describe(Result.NotFound("x")).ShouldBe("failure:x");
        ResultContractTestsHelpers.Describe(Result.NotFound<int>("y")).ShouldBe("failure:y");
    }

    [Fact]
    public async Task Open_generic_validation_behavior_short_circuits_for_both_response_shapes()
    {
        // Arrange
        var plain = await ResultContractTestsHelpers.ValidationBehavior<Result>.Run(string.Empty, () => ValueTask.FromResult(Result.Ok()));
        var generic = await ResultContractTestsHelpers.ValidationBehavior<Result<int>>.Run(string.Empty, () => ValueTask.FromResult(Result.Ok(7)));

        // Act
        var passed = await ResultContractTestsHelpers.ValidationBehavior<Result<int>>.Run("ok", () => ValueTask.FromResult(Result.Ok(7)));

        // Assert
        plain.Status.ShouldBe(ResultStatus.Invalid);
        generic.Status.ShouldBe(ResultStatus.Invalid);
        generic.ErrorDetails!.ValidationErrors!["name"].ShouldBe(["Name is required"]);
        passed.Value.ShouldBe(7);
    }
}
