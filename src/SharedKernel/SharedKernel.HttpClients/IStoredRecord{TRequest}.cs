// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

namespace SharedKernel.HttpClients;

/// <summary>Is a record of an API that a form shows, and that can change while the form is open.</summary>
/// <typeparam name="TRequest">The values that the form sends.</typeparam>
public interface IStoredRecord<TRequest>
    where TRequest : class
{
    /// <summary>Reads the stored record as the values that a form would send for it.</summary>
    /// <param name="request">The current values of the form.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<HttpOutcome<TRequest>> ReadStored(TRequest request, CancellationToken ct);

    /// <summary>Returns whether the API stores the same record for both, so a difference that the API removes does not count.</summary>
    /// <param name="first">The values of a form or of a stored record.</param>
    /// <param name="second">The values of a form or of a stored record.</param>
    bool AreSame(TRequest first, TRequest second);
}
