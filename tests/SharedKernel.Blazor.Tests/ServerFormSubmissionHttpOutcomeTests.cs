using System.Net;
using Microsoft.AspNetCore.Components.Forms;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests a form whose save answers with an <see cref="HttpOutcome"/>.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ServerFormSubmissionHttpOutcomeTests
{
    private const string FailureMessage = "We could not save. Try again later.";
    private const string ConflictMessage = "Someone else changed this. Reload and try again.";
    private const string NotFoundMessage = "This record no longer exists.";
    private const string ServerText = "secret server detail";

    private readonly EditContext _context = new(new ServerValidationModel());

    [Fact]
    public async Task A_succeeded_outcome_saves_without_an_error()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);

        // Act
        var saved = await submission.Submit(() => Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.Created, location: null)));

        // Assert
        saved.ShouldBeTrue();
        submission.Error.ShouldBeNull();
        submission.Summary.ShouldBeEmpty();
        submission.IsSaving.ShouldBeFalse();
    }

    [Fact]
    public async Task A_validation_problem_places_its_errors_on_the_fields_and_in_the_summary()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);
        var outcome = new HttpOutcome
        {
            Kind = HttpOutcomeKind.ValidationProblem,
            StatusCode = HttpStatusCode.BadRequest,
            ValidationErrors = new Dictionary<string, string[]> { ["Name"] = ["Name is required."] },
        };

        // Act
        var saved = await submission.Submit(() => Task.FromResult(outcome));

        // Assert
        saved.ShouldBeFalse();
        submission.Error.ShouldBeNull();
        submission.Summary.Select(item => (item.TargetId, item.Message)).ShouldBe([("form-Name", "Name is required.")]);
        _context.GetValidationMessages(_context.Field("Name")).ShouldBe(["Name is required."]);
    }

    [Fact]
    public async Task A_validation_problem_that_cannot_all_be_shown_adds_the_failure_message()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);
        var outcome = new HttpOutcome
        {
            Kind = HttpOutcomeKind.ValidationProblem,
            ValidationErrors = new Dictionary<string, string[]> { ["Unknown"] = [ServerText] },
        };

        // Act
        await submission.Submit(() => Task.FromResult(outcome));

        // Assert
        submission.Error.ShouldBe(FailureMessage);
        submission.Error.ShouldNotContain(ServerText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpOutcomeKind.Conflict, ConflictMessage)]
    [InlineData(HttpOutcomeKind.PreconditionFailed, ConflictMessage)]
    [InlineData(HttpOutcomeKind.NotFound, NotFoundMessage)]
    [InlineData(HttpOutcomeKind.Forbidden, FailureMessage)]
    [InlineData(HttpOutcomeKind.TransportFailure, FailureMessage)]
    [InlineData(HttpOutcomeKind.TimedOut, FailureMessage)]
    [InlineData(HttpOutcomeKind.UnexpectedStatus, FailureMessage)]
    public async Task A_failed_outcome_shows_the_fixed_message_of_its_kind(HttpOutcomeKind kind, string expected)
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);
        var outcome = new HttpOutcome { Kind = kind, Message = ServerText };

        // Act
        var saved = await submission.Submit(() => Task.FromResult(outcome));

        // Assert
        saved.ShouldBeFalse();
        submission.Error.ShouldBe(expected);
    }

    [Fact]
    public async Task A_second_submit_while_saving_does_nothing()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);
        var release = new TaskCompletionSource<HttpOutcome>();
        var first = submission.Submit(() => release.Task);

        // Act
        var second = await submission.Submit(() => Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, location: null)));

        // Assert
        second.ShouldBeFalse();
        submission.IsSaving.ShouldBeTrue();
        release.SetResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, location: null));
        var firstResult = await first;
        firstResult.ShouldBeTrue();
    }

    [Fact]
    public async Task A_client_side_message_blocks_the_save()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);
        var store = new ValidationMessageStore(_context);
        store.Add(_context.Field("Name"), "Typed text is not a name.");
        var called = false;

        // Act
        var saved = await submission.Submit(() =>
        {
            called = true;
            return Task.FromResult(HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, location: null));
        });

        // Assert
        called.ShouldBeFalse();
        saved.ShouldBeFalse();
    }

    [Fact]
    public async Task A_thrown_save_resets_the_saving_flag_and_propagates()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);

        // Act
        Func<Task> submit = async () => await submission.Submit((Func<Task<HttpOutcome>>)(() => throw new InvalidOperationException("boom")));

        // Assert
        await submit.ShouldThrow<InvalidOperationException>();
        submission.IsSaving.ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_save_is_refused()
    {
        // Arrange
        using var submission = ServerFormSubmissionFixtures.Create(_context, FailureMessage, ConflictMessage, NotFoundMessage);

        // Act
        Func<Task> submit = async () => await submission.Submit((Func<Task<HttpOutcome>>)null!);

        // Assert
        await submit.ShouldThrow<ArgumentNullException>();
    }
}
