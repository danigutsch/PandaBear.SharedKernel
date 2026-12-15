// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Net;

namespace SharedKernel.HttpClients;

/// <summary>Reads the outcomes of the requests for one stored record.</summary>
public static class StoredRecordOutcomes
{
    /// <summary>Returns whether the API already has the record. No other conflict has a location.</summary>
    /// <param name="outcome">The outcome of a create.</param>
    public static bool AlreadyExisted(this HttpOutcome outcome) => outcome is { Kind: HttpOutcomeKind.Conflict, Location: not null };

    /// <summary>Finds the values of a form in what a read returned, and keeps its entity tag. A read without them is not found.</summary>
    /// <param name="outcome">The outcome of the read.</param>
    /// <param name="find">Returns the values of the form, or null when the read does not contain the record.</param>
    /// <typeparam name="TStored">What the API returns.</typeparam>
    /// <typeparam name="TRequest">The values that the form sends.</typeparam>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static HttpOutcome<TRequest> Find<TStored, TRequest>(this HttpOutcome<TStored> outcome, Func<TStored, TRequest?> find)
        where TRequest : class
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(find);

        if (outcome is not { Kind: HttpOutcomeKind.Succeeded, Value: { } stored })
        {
            return new HttpOutcome<TRequest>
            {
                Kind = outcome.Kind,
                StatusCode = outcome.StatusCode
            };
        }

        return find(stored) is { } found
            ? HttpOutcomeMapper.Succeeded(HttpStatusCode.OK, found) with
            {
                ETag = outcome.ETag
            }
            : HttpOutcomeMapper.Status<TRequest>(HttpOutcomeKind.NotFound, HttpStatusCode.NotFound);
    }
}
