namespace SharedKernel.AspNetCore.Consent;

/// <summary>Marks that <c>AddConsent</c> was called, so <c>UseConsent</c> and <c>MapConsent</c> can name the missing registration.</summary>
internal sealed class ConsentRegistered;
