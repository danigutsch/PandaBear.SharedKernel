using System.Net;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the subject alternative name of a minted certificate and finds the declared names that a certificate does not cover.</summary>
internal static class PostgresTlsNames
{
    /// <summary>Builds the extension, an IP address entry for an address and a DNS entry for anything else.</summary>
    /// <param name="names">The declared names.</param>
    internal static X509Extension Extension(IEnumerable<string> names)
    {
        var builder = new SubjectAlternativeNameBuilder();
        foreach (var name in names)
        {
            if (IPAddress.TryParse(name, out var address))
            {
                builder.AddIpAddress(address);
            }
            else
            {
                builder.AddDnsName(name);
            }
        }

        return builder.Build();
    }

    /// <summary>Returns the declared names that the certificate's subject alternative name lacks. A DNS name matches case-insensitively and an address by value.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="names">The declared names.</param>
    internal static IReadOnlyList<string> Missing(X509Certificate2 certificate, IEnumerable<string> names)
    {
        var extension = certificate.Extensions.FirstOrDefault(static e => e.Oid?.Value == "2.5.29.17");
        if (extension is null)
        {
            return [.. names];
        }

        var alternative = new X509SubjectAlternativeNameExtension(extension.RawData, extension.Critical);
        var dns = alternative.EnumerateDnsNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var addresses = alternative.EnumerateIPAddresses().ToHashSet();
        return [.. names.Where(name => IPAddress.TryParse(name, out var address) ? !addresses.Contains(address) : !dns.Contains(name))];
    }
}
