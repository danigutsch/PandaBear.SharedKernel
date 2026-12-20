using Microsoft.AspNetCore.Components.Forms;
using SharedKernel.Results;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the reporting of unexpected exceptions of a save and the repeated create flow through a form.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ServerFormSubmissionExceptionTests : IDisposable
{
    private const string FailureMessage = "We could not save. Try again later.";
    private const string ConflictMessage = "Someone else changed this. Reload and try again.";

    private readonly List<Exception> _reported = [];
    private readonly EditContext _context = new(new ServerValidationModel());
    private readonly ServerFormSubmission _submission;

    /// <summary>Creates a form that reports exceptions.</summary>
    public ServerFormSubmissionExceptionTests() =>
        _submission = new ServerFormSubmission(_context, ServerValidationFixtures.Options(), field => "form-" + field, FailureMessage)
        {
            ConflictMessage = ConflictMessage,
            ExceptionReported = _reported.Add,
        };

    [Fact]
    public async Task An_exception_of_an_outcome_save_is_reported_once_and_shown_as_the_failure_message()
    {
        // Arrange
        var failure = new InvalidOperationException("boom");

        // Act
        var saved = await _submission.Submit((Func<Task<HttpOutcome>>)(() => throw failure));

        // Assert
        saved.ShouldBeFalse();
        _reported.ShouldBe([failure]);
        _submission.Error.ShouldBe(FailureMessage);
        _submission.Summary.ShouldBeEmpty();
        _submission.IsSaving.ShouldBeFalse();
    }

    [Fact]
    public async Task An_exception_of_a_result_save_is_reported_once_and_shown_as_the_failure_message()
    {
        // Arrange
        var failure = new InvalidOperationException("boom");

        // Act
        var saved = await _submission.Submit((Func<Task<Result>>)(() => throw failure));

        // Assert
        saved.ShouldBeFalse();
        _reported.ShouldBe([failure]);
        _submission.Error.ShouldBe(FailureMessage);
    }

    [Fact]
    public async Task A_timeout_that_surfaces_as_a_cancellation_is_reported_as_a_failure()
    {
        // Arrange
        var timeout = new TaskCanceledException("The request timed out.");

        // Act
        var saved = await _submission.Submit((Func<Task<HttpOutcome>>)(() => throw timeout));

        // Assert
        saved.ShouldBeFalse();
        _reported.ShouldBe([timeout]);
        _submission.Error.ShouldBe(FailureMessage);
    }

    [Fact]
    public async Task A_later_successful_save_clears_the_error_of_a_reported_exception()
    {
        // Arrange
        await _submission.Submit((Func<Task<HttpOutcome>>)(() => throw new InvalidOperationException("boom")));

        // Act
        var saved = await _submission.Submit(() => Task.FromResult(HttpOutcomeMapper.Succeeded(System.Net.HttpStatusCode.OK, location: null)));

        // Assert
        saved.ShouldBeTrue();
        _submission.Error.ShouldBeNull();
        _reported.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_create_repeated_after_a_lost_reply_saves_without_an_error()
    {
        // Arrange
        var record = new CreatedNameRecord { LoseNextReply = true };
        var repeated = new RepeatedCreate<NameRequest>();
        var request = new NameRequest("Ana");
        var first = await _submission.Submit(async () => await repeated.Submit(request, record, CancellationToken.None));

        // Act
        var second = await _submission.Submit(async () => await repeated.Submit(request, record, CancellationToken.None));

        // Assert
        first.ShouldBeFalse();
        _reported.Count.ShouldBe(1);
        second.ShouldBeTrue();
        _submission.Error.ShouldBeNull();
        repeated.Status.ShouldBe(RepeatedCreateStatus.None);
    }

    [Fact]
    public async Task A_create_repeated_with_other_values_shows_the_conflict_and_the_status_for_the_notice()
    {
        // Arrange
        var record = new CreatedNameRecord { LoseNextReply = true };
        var repeated = new RepeatedCreate<NameRequest>();
        await _submission.Submit(async () => await repeated.Submit(new NameRequest("Ana"), record, CancellationToken.None));

        // Act
        var saved = await _submission.Submit(async () => await repeated.Submit(new NameRequest("Bia"), record, CancellationToken.None));

        // Assert
        saved.ShouldBeFalse();
        _submission.Error.ShouldBe(ConflictMessage);
        repeated.Status.ShouldBe(RepeatedCreateStatus.ChangesNotSaved);
    }

    [Fact]
    public async Task A_record_form_reports_the_exception_of_its_save()
    {
        // Arrange
        var failure = new InvalidOperationException("boom");
        using var submission = ServerFormSubmission.ForRecord(_context, ["Name"], "form", "record", exceptionReported: _reported.Add);

        // Act
        var saved = await submission.Submit((Func<Task<HttpOutcome>>)(() => throw failure));

        // Assert
        saved.ShouldBeFalse();
        _reported.ShouldBe([failure]);
        submission.Error.ShouldBe("We could not save the record. Try again later.");
    }

    [Fact]
    public async Task An_edit_session_reports_the_exception_of_the_save_of_its_submission()
    {
        // Arrange
        var failure = new InvalidOperationException("boom");
        using var session = new EditSession<Guid, EditSessionForm, EditSessionRecord>(["Name"], "item", "item", exceptionReported: _reported.Add);
        await session.Sync(null, _ => ValueTask.FromResult(Result.Ok(new EditSessionRecord("x", 1))), EditSessionFixtures.Fill);

        // Act
        var saved = await session.Submission!.Submit((Func<Task<Result>>)(() => throw failure));

        // Assert
        saved.ShouldBeFalse();
        _reported.ShouldBe([failure]);
    }

    /// <inheritdoc />
    public void Dispose() => _submission.Dispose();
}
