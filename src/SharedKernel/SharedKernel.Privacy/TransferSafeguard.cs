namespace SharedKernel.Privacy;

/// <summary>The safeguard that the operator states for a transfer of personal data to another region.</summary>
public enum TransferSafeguard
{
    /// <summary>A decision of the competent authority that the destination protects personal data adequately.</summary>
    AdequacyDecision = 0,

    /// <summary>Standard contractual clauses between the operator and the recipient.</summary>
    StandardContractualClauses = 1,

    /// <summary>The visitor's specific consent to the transfer.</summary>
    Consent = 2,
}
