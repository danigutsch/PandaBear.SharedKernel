using System.Globalization;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Judges what an endpoint presented: how long the certificate lasts, whether it covers the declared name and whether its chain is trusted.</summary>
internal static class EndpointCertificateVerdicts
{
    /// <summary>Returns the verdicts of one observation. An endpoint without a certificate has one failing verdict, and nothing else about it is claimed.</summary>
    /// <param name="target">The endpoint.</param>
    /// <param name="observation">What it presented.</param>
    /// <param name="section">The thresholds.</param>
    /// <param name="trust">What the chain is validated against.</param>
    /// <param name="now">The time the expiry is measured from.</param>
    internal static IReadOnlyList<SmokeVerdict> Judge(EndpointCertificateTarget target, EndpointCertificateObservation observation, EndpointCertificateSection section, EndpointTrust trust, DateTimeOffset now)
    {
        if (observation.Certificate is not { } certificate)
        {
            return [SmokeVerdict.Unproven($"{target.Label}: unreachable, no TLS handshake: {observation.Failure}; the certificate is unproven")];
        }

        var days = (int)Math.Floor((new DateTimeOffset(certificate.NotAfter.ToUniversalTime()) - now).TotalDays);
        var dates = string.Create(CultureInfo.InvariantCulture, $"issued {certificate.NotBefore.ToUniversalTime():yyyy-MM-dd}, expires {certificate.NotAfter.ToUniversalTime():yyyy-MM-dd} ({days} days left)");
        var untrusted = trust.Untrusted(certificate, observation.Intermediates);
        return
        [
            Expiry(target, section, days, dates),
            observation.NameCovered
                ? SmokeVerdict.Pass($"{target.Label}: the certificate covers {target.Name}")
                : SmokeVerdict.Fail($"{target.Label}: the certificate does not cover the name {target.Name}; it covers {Names(certificate)}"),
            untrusted is null
                ? SmokeVerdict.Pass($"{target.Label}: the chain is trusted by {trust.Description}, issued by '{SmokeText.Excerpt(certificate.Issuer)}'")
                : SmokeVerdict.Fail($"{target.Label}: the chain is not trusted by {trust.Description} ({untrusted}); issuer '{SmokeText.Excerpt(certificate.Issuer)}'")
        ];
    }

    private static string Names(X509Certificate2 certificate)
    {
        var extension = certificate.Extensions.FirstOrDefault(static e => e.Oid?.Value == "2.5.29.17");
        if (extension is null)
        {
            return "no subject alternative name";
        }

        var alternative = new X509SubjectAlternativeNameExtension(extension.RawData, extension.Critical);
        var names = alternative.EnumerateDnsNames().Concat(alternative.EnumerateIPAddresses().Select(static ip => ip.ToString())).Take(5).ToArray();
        return names.Length == 0 ? "no DNS name or address" : SmokeText.Excerpt(string.Join(", ", names));
    }

    private static SmokeVerdict Expiry(EndpointCertificateTarget target, EndpointCertificateSection section, int days, string dates)
    {
        if (days < section.MinDays)
        {
            return SmokeVerdict.Fail($"{target.Label}: certificate expires in {days} days (< {section.MinDays}), {dates}; the renewer is not keeping up");
        }

        return section.WarnDays is { } warn && days < warn
            ? SmokeVerdict.Pass($"WARNING {target.Label}: certificate {dates} is inside the warning window of {warn} days")
            : SmokeVerdict.Pass($"{target.Label}: certificate {dates}");
    }
}
