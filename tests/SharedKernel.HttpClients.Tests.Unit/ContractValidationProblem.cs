using System.Net;
using System.Text;

namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Responses, the validation call and assertions of the contract HTTP validation tests.</summary>
internal static class ContractValidationProblem
{
    /// <summary>Creates a <c>400 Bad Request</c> response with the body as <c>application/problem+json</c>.</summary>
    /// <param name="body">The body text.</param>
    /// <returns>The response message.</returns>
    public static HttpResponseMessage Response(string body)
    {
        return new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/problem+json")
        };
    }

    /// <summary>Runs the validation of the response that throws when it is a failure.</summary>
    /// <param name="response">The response to validate.</param>
    /// <returns>A task that completes when the validation finishes.</returns>
    public static async Task Validate(HttpResponseMessage response)
    {
        await ContractHttpValidation.EnsureSuccessOrThrowValidationException(
            response,
            ContractHttpValidationTestsJsonContext.Default.ContractValidationProblemDto,
            TestContext.Current.CancellationToken);
    }

    /// <summary>Asserts the exception reports a <c>400 Bad Request</c> without field errors and with the message.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="message">The expected message.</param>
    public static void ShouldHaveNoErrors(this ContractValidationException exception, string message)
    {
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        exception.ValidationErrors.ShouldBeEmpty();
        exception.Message.ShouldBe(message);
    }
}
