using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>The certificate authorities that an endpoint's chain is validated against: a declared PEM bundle, or the system store.</summary>
internal sealed class EndpointTrust : IDisposable
{
    private readonly X509Certificate2Collection roots = [];

    private EndpointTrust() { }

    /// <summary>Gets the name of the trust, for a verdict.</summary>
    internal string Description { get; private set; } = "the system store";

    /// <summary>Reads the declared bundle, or uses the system store when none is declared.</summary>
    /// <param name="bundle">The PEM bytes of the declared authorities, or <see langword="null"/>.</param>
    /// <exception cref="InvalidDataException">The bundle holds no certificate.</exception>
    internal static EndpointTrust Open(byte[]? bundle)
    {
        var trust = new EndpointTrust();
        if (bundle is null)
        {
            return trust;
        }

        try
        {
            trust.roots.ImportFromPem(System.Text.Encoding.ASCII.GetString(bundle));
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or ArgumentException)
        {
            trust.Dispose();
            throw new InvalidDataException("The declared CA bundle is not PEM.", ex);
        }

        if (trust.roots.Count == 0)
        {
            trust.Dispose();
            throw new InvalidDataException("The declared CA bundle holds no certificate.");
        }

        trust.Description = "the declared CA bundle";
        return trust;
    }

    /// <summary>Creates a chain policy that validates server authentication against this trust, without revocation or downloads.</summary>
    /// <param name="ignoreTime">Whether validity dates are left to the caller, which reports expiry apart from trust.</param>
    internal X509ChainPolicy Policy(bool ignoreTime)
    {
        var policy = new X509ChainPolicy { RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        policy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1"));
        if (ignoreTime)
        {
            policy.VerificationFlags = X509VerificationFlags.IgnoreNotTimeValid;
        }

        if (roots.Count > 0)
        {
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.CustomTrustStore.AddRange(roots);
        }

        return policy;
    }

    /// <summary>Builds the chain of a certificate and returns why it is not trusted, or <see langword="null"/> when it is.</summary>
    /// <param name="leaf">The certificate that the endpoint presented.</param>
    /// <param name="intermediates">The other certificates that it presented.</param>
    internal string? Untrusted(X509Certificate2 leaf, IEnumerable<X509Certificate2> intermediates)
    {
        using var chain = new X509Chain { ChainPolicy = Policy(ignoreTime: true) };
        foreach (var certificate in intermediates)
        {
            chain.ChainPolicy.ExtraStore.Add(certificate);
        }

        return chain.Build(leaf) ? null : string.Join(", ", chain.ChainStatus.Select(static status => status.Status).Distinct());
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var certificate in roots)
        {
            certificate.Dispose();
        }
    }
}
