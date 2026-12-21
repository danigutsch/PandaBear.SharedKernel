// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Net;

namespace SharedKernel.HttpClients;

/// <summary>
/// Keeps what one create form sent, so that a form sent again after a lost reply never reports later edits as saved.
/// Use one instance for each record identifier.
/// </summary>
/// <typeparam name="TRequest">The values that the form sends.</typeparam>
public sealed class RepeatedCreate<TRequest>
    where TRequest : class
{
    private readonly RecordEdit<TRequest> _edit = new();
    private Uri? _location;
    private bool _updated;

    /// <summary>Gets whether the latest values of the form are stored.</summary>
    public RepeatedCreateStatus Status
    {
        get; private set;
    }

    /// <summary>Gets whether the API has an earlier version of the record, so the next submit of an updatable record saves changes.</summary>
    public bool HasEarlierVersion => Status != RepeatedCreateStatus.None;

    /// <summary>Creates the record. When an earlier version is known and the API can update the record, saves the changes to it instead.</summary>
    /// <param name="request">The current values of the form.</param>
    /// <param name="record">The record of the form.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>
    /// A success when the API stores the current values, also when an earlier attempt stored them. A conflict with a location when
    /// the API stores other values: <see cref="Status"/> then says why. Any other outcome is the failure of the request.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="record"/> is null.</exception>
    public async Task<HttpOutcome> Submit(TRequest request, ICreatedRecord<TRequest> record, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(record);

        return HasEarlierVersion && record is IUpdatableRecord<TRequest> updatable
            ? await SaveChanges(request, updatable, ct).ConfigureAwait(false)
            : await Create(request, record, ct).ConfigureAwait(false);
    }

    private async Task<HttpOutcome> Create(TRequest request, ICreatedRecord<TRequest> record, CancellationToken ct)
    {
        Status = RepeatedCreateStatus.None;
        _edit.Remember(request, record);
        var outcome = await record.Create(request, ct).ConfigureAwait(false);
        if (!outcome.AlreadyExisted())
        {
            return outcome;
        }

        _location = outcome.Location;
        if (!_updated && _edit.OwnVersions == 1)
        {
            // WHY: every attempt sent these values, so they are the stored ones.
            return Stored();
        }

        // WHY: more than one version was sent, and only the API knows which one it stored.
        var stored = await record.ReadStored(request, ct).ConfigureAwait(false);
        if (stored is not { Kind: HttpOutcomeKind.Succeeded, Value: { } current })
        {
            Status = RepeatedCreateStatus.ChangesNotSaved;
            return outcome;
        }

        if (record.AreSame(current, request))
        {
            return Stored();
        }

        Status = record is not IUpdatableRecord<TRequest> || _edit.IsOwn(current, record)
            ? RepeatedCreateStatus.ChangesNotSaved
            : RepeatedCreateStatus.ChangedByOthers;
        return outcome;
    }

    private async Task<HttpOutcome> SaveChanges(TRequest request, IUpdatableRecord<TRequest> record, CancellationToken ct)
    {
        Status = RepeatedCreateStatus.ChangesNotSaved;
        var outcome = await _edit.Save(request, record, ct).ConfigureAwait(false);
        if (outcome.Kind == HttpOutcomeKind.Succeeded)
        {
            _updated = true;
            return Stored();
        }

        if (!_edit.ChangedByOthers)
        {
            return outcome;
        }

        Status = RepeatedCreateStatus.ChangedByOthers;
        return new HttpOutcome
        {
            Kind = HttpOutcomeKind.Conflict,
            StatusCode = HttpStatusCode.Conflict,
            Location = _location
        };
    }

    private HttpOutcome Stored()
    {
        Status = RepeatedCreateStatus.None;
        return HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, _location);
    }
}
