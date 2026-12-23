using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>What a visitor has consented to for the current request.</summary>
public sealed class ConsentState
{
    private readonly ConsentCategory[] _granted;

    /// <summary>Initializes the state.</summary>
    /// <param name="granted">The granted categories.</param>
    /// <param name="catalogVersion">The catalog version.</param>
    /// <param name="decidedAt">When the visitor decided.</param>
    /// <param name="decisionNeeded">Whether the visitor should be asked.</param>
    /// <param name="privacySignal">Whether a privacy signal denied the categories.</param>
    /// <param name="recordId">The id of the record of the decision, or <see langword="null"/>.</param>
    internal ConsentState(IEnumerable<ConsentCategory> granted, string catalogVersion, DateTimeOffset? decidedAt, bool decisionNeeded, bool privacySignal, string? recordId = null)
    {
        _granted = granted.Distinct().Order().ToArray();
        CatalogVersion = catalogVersion;
        DecidedAt = decidedAt;
        IsDecisionNeeded = decisionNeeded;
        PrivacySignalDenied = privacySignal;
        RecordId = recordId;
    }

    /// <summary>
    /// Gets the categories the visitor consented to, ascending. <see cref="ConsentCategory.StrictlyNecessary"/> is always in it. Without
    /// a decision it also holds the declared categories that need no consent: no declaration of them requires it.
    /// </summary>
    public IReadOnlyList<ConsentCategory> GrantedCategories => _granted;

    /// <summary>Gets the version of the privacy catalog that the decision answered, or the current version when there is no valid decision.</summary>
    public string CatalogVersion { get; }

    /// <summary>Gets when the visitor decided, or <see langword="null"/> when there is no valid decision for the current catalog.</summary>
    public DateTimeOffset? DecidedAt { get; }

    /// <summary>
    /// Gets a value indicating whether the visitor should be asked: some declaration requires consent, the visitor has no valid decision
    /// for the current catalog version, and no honoured privacy signal has already answered.
    /// </summary>
    public bool IsDecisionNeeded { get; }

    /// <summary>Gets a value indicating whether <c>Sec-GPC: 1</c> or <c>DNT: 1</c> denied every category except strictly necessary, because the visitor made no explicit decision.</summary>
    public bool PrivacySignalDenied { get; }

    /// <summary>
    /// Gets the id of the <see cref="ConsentRecord" /> of the visitor's decision, as the consent cookie carries it, or
    /// <see langword="null" /> when there is no valid decision or it was made without an <see cref="IConsentRecordStore" />. An
    /// application can show it to the visitor, who can quote it to ask about their record. The cookie is not signed, so the id proves
    /// nothing by itself: look the record up in the store.
    /// </summary>
    public string? RecordId { get; }

    /// <summary>Tells whether a category is granted.</summary>
    /// <param name="category">The category.</param>
    /// <returns><see langword="true"/> when the visitor consented to it, or it is strictly necessary, or the catalog declares it and nothing in it needs consent.</returns>
    public bool IsGranted(ConsentCategory category) => _granted.Contains(category);
}
