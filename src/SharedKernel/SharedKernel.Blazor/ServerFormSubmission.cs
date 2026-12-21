using Microsoft.AspNetCore.Components.Forms;
using SharedKernel.BuildingBlocks;
using SharedKernel.HttpClients;
using SharedKernel.Results;

namespace SharedKernel.Blazor;

/// <summary>
/// The state of a form that submits to a server: whether it is saving, the field errors shown on the fields and in an
/// <see cref="ErrorSummary"/>, and a fixed general error for everything that cannot be shown on a field.
/// </summary>
/// <remarks>
/// Replaces the saving flag, the binder and the error bookkeeping each form would otherwise repeat. The saving flag is reset even when
/// the save throws, so a failed call never leaves the form stuck. Dispose it with the form. Use it on the renderer's synchronization context.
/// <see cref="Submit(Func{Task{Result}})"/> must be called on the renderer's dispatcher, as a component event handler does; from other code use <c>InvokeAsync</c>.
/// </remarks>
public sealed class ServerFormSubmission : IDisposable
{
    private readonly EditContext _editContext;
    private readonly ServerValidationOptions _options;
    private readonly ServerValidationBinder _binder;
    private readonly Func<string, string> _fieldId;
    private readonly string _failureMessage;

    /// <summary>Initializes the submission state for an edit context.</summary>
    /// <param name="editContext">The edit context that shows the field messages.</param>
    /// <param name="options">The accepted fields and bounds.</param>
    /// <param name="fieldId">Maps a known field name to the HTML id of its control, for the summary links.</param>
    /// <param name="failureMessage">The fixed text shown when a failure cannot be shown on a field. It is never server text.</param>
    /// <exception cref="ArgumentNullException">A value is null.</exception>
    public ServerFormSubmission(EditContext editContext, ServerValidationOptions options, Func<string, string> fieldId, string failureMessage)
    {
        ArgumentNullException.ThrowIfNull(fieldId);
        ArgumentNullException.ThrowIfNull(failureMessage);

        _binder = new ServerValidationBinder(editContext, options);
        _editContext = editContext;
        _options = options;
        _fieldId = fieldId;
        _failureMessage = failureMessage;
    }

    /// <summary>
    /// Creates the submission of a form that edits one kind of record, with the repeated default messages and the control ids
    /// <c>{idPrefix}-{field}</c>, where a nested field path has its dots and list indexes as hyphens (<see cref="FieldIds.For" />).
    /// </summary>
    /// <param name="editContext">The edit context that shows the field messages.</param>
    /// <param name="knownFields">The model field names the form can display.</param>
    /// <param name="idPrefix">The prefix of the control ids; the id of a field is <see cref="FieldIds.For" />.</param>
    /// <param name="noun">The lowercase name of the record, for example <c>customer</c>, used in the default messages.</param>
    /// <param name="invalidMessage">The field message for unusable server messages; defaults to "This value is not valid."</param>
    /// <param name="failureMessage">The general failure message; defaults to "We could not save the {noun}. Try again later."</param>
    /// <param name="conflictMessage">The conflict message; defaults to "The {noun} was changed or removed by someone else. Reload the page and try again."</param>
    /// <param name="notFoundMessage">The not found message; defaults to "That {noun} no longer exists."</param>
    /// <param name="exceptionReported">Receives an exception thrown by a save; see <see cref="ExceptionReported"/>. <see langword="null"/> lets it propagate.</param>
    /// <returns>The submission; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">A required value is null.</exception>
    /// <exception cref="ArgumentException">The prefix or the noun is blank, or a given message is blank.</exception>
    public static ServerFormSubmission ForRecord(
        EditContext editContext,
        IEnumerable<string> knownFields,
        string idPrefix,
        string noun,
        string? invalidMessage = null,
        string? failureMessage = null,
        string? conflictMessage = null,
        string? notFoundMessage = null,
        Action<Exception>? exceptionReported = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idPrefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(noun);

        return new ServerFormSubmission(
            editContext,
            new ServerValidationOptions(knownFields, invalidMessage ?? "This value is not valid."),
            field => FieldIds.For(idPrefix, field),
            failureMessage ?? $"We could not save the {noun}. Try again later.")
        {
            ConflictMessage = conflictMessage ?? $"The {noun} was changed or removed by someone else. Reload the page and try again.",
            NotFoundMessage = notFoundMessage ?? $"That {noun} no longer exists.",
            ExceptionReported = exceptionReported,
        };
    }

    /// <summary>
    /// Gets the fixed text shown when the save fails with <see cref="ResultStatus.Conflict"/> (the row was changed or removed by
    /// someone else, so a retry fails the same way). It is never server text. <see langword="null"/> falls back to the failure message.
    /// </summary>
    public string? ConflictMessage { get; init; }

    /// <summary>
    /// Gets the fixed text shown when the save fails with <see cref="ResultStatus.NotFound"/> (the record is gone). It is never
    /// server text. <see langword="null"/> falls back to the failure message.
    /// </summary>
    public string? NotFoundMessage { get; init; }

    /// <summary>
    /// Gets the callback that receives an exception thrown by a save, once, for your logging or telemetry. When it is set, the
    /// exception does not propagate: the save counts as a failure, the fixed failure message is shown as <see cref="Error"/>, and
    /// <see cref="Submit(Func{Task{Result}})"/> returns <see langword="false"/>. A timeout that surfaces as a cancellation is
    /// reported too, because a submit has no token of its own. When it is <see langword="null"/>, an exception propagates.
    /// </summary>
    public Action<Exception>? ExceptionReported { get; init; }

    /// <summary>Gets whether a save is in progress; use it to disable the submit button.</summary>
    public bool IsSaving { get; private set; }

    /// <summary>Gets the general error to show, or <see langword="null"/> when there is none.</summary>
    public string? Error { get; private set; }

    /// <summary>Gets the error summary entries for the field errors of the last save.</summary>
    public IReadOnlyList<ErrorSummaryItem> Summary { get; private set; } = [];

    /// <summary>
    /// Validates the edit context and, when it has no messages, runs a save and records its outcome. A call made while a save is
    /// already running does nothing and returns <see langword="false"/>, so a double click cannot save twice. Messages already on
    /// the context for known fields (for example an input component's parse error) block the save and are listed in <see cref="Summary"/>.
    /// </summary>
    /// <param name="save">The save; a failed result is shown, an exception is reported through <see cref="ExceptionReported"/> or propagates.</param>
    /// <returns><see langword="true"/> when the save ran and succeeded.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="save"/> is <see langword="null"/>.</exception>
    public async Task<bool> Submit(Func<Task<Result>> save)
    {
        ArgumentNullException.ThrowIfNull(save);

        return await Run(
            async () =>
            {
                var result = await save().ConfigureAwait(true);
                return (result.IsSuccess, result.Status, result.ValidationErrors());
            }).ConfigureAwait(true);
    }

    /// <summary>
    /// Validates the edit context and, when it has no messages, runs a save that answers with an <see cref="HttpOutcome"/> and records its
    /// outcome, as <see cref="Submit(Func{Task{Result}})"/> does for a <see cref="Result"/>. A <see cref="HttpOutcomeKind.ValidationProblem"/>
    /// places its errors on the fields; <see cref="HttpOutcomeKind.Conflict"/> and <see cref="HttpOutcomeKind.PreconditionFailed"/> show
    /// <see cref="ConflictMessage"/>; <see cref="HttpOutcomeKind.NotFound"/> shows <see cref="NotFoundMessage"/>; every other failure, and a
    /// validation problem whose errors cannot all be shown on a field, shows the fixed failure message. Text from the server is never shown.
    /// </summary>
    /// <param name="save">The save; a failed outcome is shown, an exception is reported through <see cref="ExceptionReported"/> or propagates.</param>
    /// <returns><see langword="true"/> when the save ran and succeeded.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="save"/> is <see langword="null"/>.</exception>
    public async Task<bool> Submit(Func<Task<HttpOutcome>> save)
    {
        ArgumentNullException.ThrowIfNull(save);

        return await Run(
            async () =>
            {
                var outcome = await save().ConfigureAwait(true);
                return (outcome.Kind == HttpOutcomeKind.Succeeded, StatusOf(outcome.Kind), outcome.ValidationErrors);
            }).ConfigureAwait(true);
    }

    private static ResultStatus StatusOf(HttpOutcomeKind kind) => kind switch
    {
        HttpOutcomeKind.Succeeded => ResultStatus.Ok,
        HttpOutcomeKind.ValidationProblem => ResultStatus.Invalid,
        HttpOutcomeKind.Conflict or HttpOutcomeKind.PreconditionFailed => ResultStatus.Conflict,
        HttpOutcomeKind.NotFound => ResultStatus.NotFound,
        _ => ResultStatus.Error,
    };

    private async Task<bool> Run(Func<Task<(bool IsSuccess, ResultStatus Status, IReadOnlyDictionary<string, string[]>? Errors)>> save)
    {
        if (IsSaving)
        {
            return false;
        }

        Error = null;
        Summary = [];

        // WHY: Raises OnValidationRequested, which clears the server messages, so only client-side messages can remain.
        if (!await _editContext.ValidateAsync(CancellationToken.None).ConfigureAwait(true))
        {
            Summary = ClientMessages();

            // WHY: Messages on fields the form does not list, or on the model, have no summary entry: show the fixed general error instead of nothing.
            Error = Summary.Count == 0 ? _failureMessage : null;
            return false;
        }

        IsSaving = true;
        (bool IsSuccess, ResultStatus Status, IReadOnlyDictionary<string, string[]>? Errors) saved;
        try
        {
            saved = await save().ConfigureAwait(true);
        }
        catch (Exception exception) when (ExceptionReported is not null && exception.ShouldHandleAsFailure(CancellationToken.None))
        {
            ExceptionReported(exception);
            saved = (false, ResultStatus.Error, null);
        }
        finally
        {
            IsSaving = false;
        }

        var placed = _binder.Apply(saved.Errors);
        Summary = placed.ToSummaryItems(_fieldId);
        Error = ErrorFor(saved.Status, saved.IsSuccess, placed.HasUnplacedErrors, Summary.Count);
        return saved.IsSuccess;
    }

    /// <summary>
    /// Hides the general <see cref="Error"/>, for example when the user acts in another part of the page and the old message no longer
    /// applies. The field errors and <see cref="Summary"/> stay, because they still describe the fields; the next submit clears
    /// everything anyway.
    /// </summary>
    public void ClearError() => Error = null;

    /// <summary>Chooses the general error for a finished save.</summary>
    /// <param name="status">The status of the save result.</param>
    /// <param name="isSuccess">Whether the save succeeded.</param>
    /// <param name="hasUnplacedErrors">Whether the server reported errors that could not be shown on a field.</param>
    /// <param name="summaryCount">The number of summary entries after the server errors were applied.</param>
    /// <returns>The fixed message to show, or <see langword="null"/> when nothing general is needed.</returns>
    internal string? ErrorFor(ResultStatus status, bool isSuccess, bool hasUnplacedErrors, int summaryCount) => status switch
    {
        ResultStatus.Invalid when !hasUnplacedErrors && summaryCount > 0 => null,
        ResultStatus.Conflict => ConflictMessage ?? _failureMessage,
        ResultStatus.NotFound => NotFoundMessage ?? _failureMessage,
        _ when isSuccess => null,
        _ => _failureMessage,
    };

    private IReadOnlyList<ErrorSummaryItem> ClientMessages() =>
        [.. _options.KnownFields
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(field => _editContext.GetValidationMessages(_editContext.Field(field))
                .Select(message => new ErrorSummaryItem(_fieldId(field), message)))];

    /// <inheritdoc />
    public void Dispose() => _binder.Dispose();
}
