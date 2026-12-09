namespace SharedKernel.Inventory.Tool;

/// <summary>Short-lived independent administration and readback transports for a transfer pair.</summary>
/// <param name="Primary">Primary management session.</param>
/// <param name="Secondary">Secondary management session.</param>
/// <param name="PrimaryReadback">Independent primary DNS listener.</param>
/// <param name="SecondaryReadback">Independent secondary DNS listener.</param>
internal sealed record DnsTransferSession(TechnitiumApi Primary, TechnitiumApi Secondary, AuthoritativeDnsReadback PrimaryReadback,
    AuthoritativeDnsReadback SecondaryReadback);
