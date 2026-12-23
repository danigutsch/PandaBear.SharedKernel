namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Keeps a record of each decision a visitor makes through the consent endpoints, so the operator can demonstrate that consent was
/// given. The consent cookie cannot: the visitor's browser holds it and can change it. Register an implementation with
/// <see cref="ConsentRecordStoreServiceCollectionExtensions.AddConsentRecordStore{TStore}" />; without one nothing is recorded.
/// </summary>
/// <remarks>
/// The application chooses where the records are kept, for how long and on which legal basis. Keeping them is itself processing of
/// personal data, which the application's privacy notice has to name.
/// </remarks>
public interface IConsentRecordStore
{
    /// <summary>Stores one record. The request of the visitor waits for it at most <see cref="ConsentOptions.RecordTimeout" />.</summary>
    /// <param name="record">The record of the decision.</param>
    /// <param name="cancellationToken">Cancelled when the visitor's request ends or the wait is over.</param>
    /// <returns>A task that completes when the record is stored.</returns>
    /// <remarks>
    /// A failure or a wait that runs out never fails the visitor's request: it is counted and logged. Consent is never honoured without
    /// its record, so a decision that grants a category is then not stored in the cookie and the visitor is asked again. A decision that
    /// grants nothing needs no proof and is stored in the cookie without a record id.
    /// </remarks>
    ValueTask Record(ConsentRecord record, CancellationToken cancellationToken);
}
