using Microsoft.AspNetCore.Http;

namespace SharedKernel.Results.AspNet.Tests.Component;

/// <summary>
/// Tests the mapping from ResultStatus values to HTTP status codes.
/// </summary>
public sealed class ResultStatusHttpExtensionsTests
{
    [Theory]
    [InlineData(ResultStatus.Ok, StatusCodes.Status200OK)]
    [InlineData(ResultStatus.Created, StatusCodes.Status201Created)]
    [InlineData(ResultStatus.Accepted, StatusCodes.Status202Accepted)]
    [InlineData(ResultStatus.NoContent, StatusCodes.Status204NoContent)]
    [InlineData(ResultStatus.Invalid, StatusCodes.Status400BadRequest)]
    [InlineData(ResultStatus.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(ResultStatus.Forbidden, StatusCodes.Status403Forbidden)]
    [InlineData(ResultStatus.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ResultStatus.Conflict, StatusCodes.Status409Conflict)]
    [InlineData(ResultStatus.Error, StatusCodes.Status500InternalServerError)]
    [InlineData(ResultStatus.CriticalError, StatusCodes.Status500InternalServerError)]
    [InlineData(ResultStatus.Unavailable, StatusCodes.Status503ServiceUnavailable)]
    public void ToHttpStatusCode_returns_expected_code_for_defined_statuses(ResultStatus status, int expectedStatusCode)
    {
        // Act
        var actual = status.ToHttpStatusCode();

        // Assert
        actual.ShouldBe(expectedStatusCode);
    }

    [Fact]
    public void ToHttpStatusCode_rejects_unknown_statuses()
    {
        // Arrange
        var unknownStatus = Enum.Parse<ResultStatus>("2147483647");

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => unknownStatus.ToHttpStatusCode()));

        // Assert
        exception.ParamName.ShouldBe("status");
    }

    [Fact]
    public void ToHttpStatusCode_rejects_the_defined_unknown_status()
    {
        // Arrange
        var status = ResultStatus.Unknown;

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>((Func<object?>)(() => status.ToHttpStatusCode()));

        // Assert
        exception.ParamName.ShouldBe("status");
        exception.ActualValue.ShouldBe(status);
        exception.Message.ShouldStartWith("The result status does not have a conventional HTTP status code.", StringComparison.Ordinal);
    }
}
