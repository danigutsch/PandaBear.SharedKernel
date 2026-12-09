namespace SharedKernel.Inventory.Tool;

/// <summary>The <c>certificates</c> section: which endpoints present which certificate, and how soon an expiry is a failure.</summary>
/// <param name="MinDays">The certificate fails when it expires in fewer whole days than this.</param>
/// <param name="WarnDays">A certificate that expires in fewer whole days than this, but not fewer than <paramref name="MinDays"/>, passes with a warning; or <see langword="null"/>.</param>
/// <param name="Trust">The repository-relative PEM bundle of the declared certificate authorities, or <see langword="null"/> for the system store.</param>
/// <param name="Targets">The endpoints.</param>
internal sealed record EndpointCertificateSection(int MinDays, int? WarnDays, string? Trust, IReadOnlyList<EndpointCertificateTarget> Targets);
