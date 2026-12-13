using Microsoft.AspNetCore.Http;
using SharedKernel.HttpCaching.AspNetCore;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Tests the 428, 400 and 412 problems of a conditional write: their status, detail, code and extension members.</summary>
public sealed class PreconditionProblemsTests
{
    private const string CodeMember = "code";

    [Fact]
    public void Each_problem_has_a_default_detail_and_a_standard_code()
    {
        // Act
        var required = PreconditionProblems.Required();
        var invalid = PreconditionProblems.InvalidIfMatch();
        var failed = PreconditionProblems.Failed();

        // Assert
        (required.StatusCode, required.ProblemDetails.Detail).ShouldBe((StatusCodes.Status428PreconditionRequired, PreconditionProblems.RequiredDetail));
        required.ProblemDetails.Extensions[CodeMember].ShouldBe("precondition_required");
        (invalid.StatusCode, invalid.ProblemDetails.Detail).ShouldBe((StatusCodes.Status400BadRequest, PreconditionProblems.InvalidIfMatchDetail));
        invalid.ProblemDetails.Extensions[CodeMember].ShouldBe("invalid_if_match");
        (failed.StatusCode, failed.ProblemDetails.Detail).ShouldBe((StatusCodes.Status412PreconditionFailed, PreconditionProblems.FailedDetail));
        failed.ProblemDetails.Extensions[CodeMember].ShouldBe("precondition_failed");
    }

    [Fact]
    public void An_extension_member_is_added_next_to_the_standard_code()
    {
        // Arrange
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { ["resource"] = "settings" };

        // Act
        var failed = PreconditionProblems.Failed("Reload and retry.", extensions);

        // Assert
        (failed.StatusCode, failed.ProblemDetails.Detail).ShouldBe((StatusCodes.Status412PreconditionFailed, "Reload and retry."));
        failed.ProblemDetails.Extensions[CodeMember].ShouldBe(PreconditionProblems.FailedCode);
        failed.ProblemDetails.Extensions["resource"].ShouldBe("settings");
    }

    [Fact]
    public void A_code_of_the_application_replaces_the_standard_code()
    {
        // Arrange
        var extensions = new Dictionary<string, object?>(StringComparer.Ordinal) { [CodeMember] = "settings.stale" };

        // Act
        var required = PreconditionProblems.Required("Send If-Match.", extensions);
        var invalid = PreconditionProblems.InvalidIfMatch("Bad If-Match.", extensions);
        var failed = PreconditionProblems.Failed("Reload and retry.", extensions);

        // Assert
        (required.StatusCode, required.ProblemDetails.Detail).ShouldBe((StatusCodes.Status428PreconditionRequired, "Send If-Match."));
        required.ProblemDetails.Extensions[CodeMember].ShouldBe("settings.stale");
        (invalid.StatusCode, invalid.ProblemDetails.Detail).ShouldBe((StatusCodes.Status400BadRequest, "Bad If-Match."));
        invalid.ProblemDetails.Extensions[CodeMember].ShouldBe("settings.stale");
        (failed.StatusCode, failed.ProblemDetails.Detail).ShouldBe((StatusCodes.Status412PreconditionFailed, "Reload and retry."));
        failed.ProblemDetails.Extensions[CodeMember].ShouldBe("settings.stale");
    }
}
