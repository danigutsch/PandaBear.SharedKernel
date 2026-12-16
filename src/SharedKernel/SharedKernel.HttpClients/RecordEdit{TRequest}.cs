// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Net;

namespace SharedKernel.HttpClients;

/// <summary>
/// Updates a stored record only while its details are ones that this form loaded or sent, so it never overwrites a change by someone else.
/// Use one instance for each form.
/// </summary>
/// <typeparam name="TRequest">The values that the form sends.</typeparam>
public sealed class RecordEdit<TRequest>
    where TRequest : class
{
    private readonly List<TRequest> _own = [];
    private string? _entityTag;

    /// <summary>Starts an edit of a record that a create form sent.</summary>
    public RecordEdit()
    {
    }

    /// <summary>Starts an edit of a record that the page loaded.</summary>
    /// <param name="loaded">The details that the page loaded.</param>
    /// <param name="entityTag">The entity tag of that read.</param>
    public RecordEdit(TRequest loaded, string? entityTag)
    {
        _own.Add(loaded);
        _entityTag = entityTag;
    }

    /// <summary>Gets whether the last save stored nothing because someone else changed the record.</summary>
    public bool ChangedByOthers
    {
        get; private set;
    }

    /// <summary>Gets how many different versions of the details this form loaded or sent.</summary>
    public int OwnVersions => _own.Count;

    /// <summary>Keeps details that this form sends, because the reply can be lost after the API stored them.</summary>
    /// <param name="request">The details.</param>
    /// <param name="record">The record of the form.</param>
    public void Remember(TRequest request, IStoredRecord<TRequest> record)
    {
        if (!IsOwn(request, record))
        {
            _own.Add(request);
        }
    }

    /// <summary>Returns whether this form loaded or sent the details.</summary>
    /// <param name="details">The details of a form or of a stored record.</param>
    /// <param name="record">The record of the form.</param>
    public bool IsOwn(TRequest details, IStoredRecord<TRequest> record) => _own.Exists(own => record.AreSame(own, details));

    /// <summary>
    /// Saves the form. When the record has a new version, reads it: the same details, for example after a change that the API itself made, are
    /// updated once more with the new entity tag. Other details are not updated.
    /// </summary>
    /// <param name="request">The current values of the form.</param>
    /// <param name="record">The record of the form.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <returns>A success when the API stores the current values. Otherwise the failure, and <see cref="ChangedByOthers"/> says whether someone else changed the record.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
    public async Task<HttpOutcome> Save(TRequest request, IUpdatableRecord<TRequest> record, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(record);

        ChangedByOthers = false;
        if (_entityTag is { } known)
        {
            var outcome = await Update(request, record, known, ct).ConfigureAwait(false);
            if (outcome.Kind != HttpOutcomeKind.PreconditionFailed)
            {
                return outcome;
            }
        }

        var stored = await record.ReadStored(request, ct).ConfigureAwait(false);
        if (stored is not { Kind: HttpOutcomeKind.Succeeded, Value: { } current, ETag: { } entityTag })
        {
            return new HttpOutcome
            {
                Kind = stored.Kind == HttpOutcomeKind.Succeeded ? HttpOutcomeKind.MalformedBody : stored.Kind,
                StatusCode = stored.StatusCode
            };
        }

        if (record.AreSame(current, request))
        {
            return Stored(request, HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, location: null));
        }

        if (!IsOwn(current, record))
        {
            ChangedByOthers = true;
            return HttpOutcomeMapper.Status(HttpOutcomeKind.Conflict, HttpStatusCode.Conflict);
        }

        _entityTag = entityTag;
        var repeated = await Update(request, record, entityTag, ct).ConfigureAwait(false);
        ChangedByOthers = repeated.Kind == HttpOutcomeKind.PreconditionFailed;
        return repeated;
    }

    private async Task<HttpOutcome> Update(TRequest request, IUpdatableRecord<TRequest> record, string entityTag, CancellationToken ct)
    {
        Remember(request, record);
        var outcome = await record.Update(request, entityTag, ct).ConfigureAwait(false);
        return outcome.Kind == HttpOutcomeKind.Succeeded ? Stored(request, outcome) : outcome;
    }

    private HttpOutcome Stored(TRequest request, HttpOutcome outcome)
    {
        _own.Clear();
        _own.Add(request);
        return outcome;
    }
}
