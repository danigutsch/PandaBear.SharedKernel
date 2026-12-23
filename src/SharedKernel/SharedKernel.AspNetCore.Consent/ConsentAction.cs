namespace SharedKernel.AspNetCore.Consent;

/// <summary>What a visitor did at the consent endpoints.</summary>
public enum ConsentAction
{
    /// <summary>The visitor accepted every category that needs consent (<see cref="ConsentTelemetry.AcceptAllDecision" />).</summary>
    AcceptAll = 0,

    /// <summary>The visitor rejected every category that needs consent, or withdrew consent (<see cref="ConsentTelemetry.RejectAllDecision" />).</summary>
    RejectAll = 1,

    /// <summary>The visitor chose some categories (<see cref="ConsentTelemetry.SelectionDecision" />).</summary>
    Selection = 2,
}
