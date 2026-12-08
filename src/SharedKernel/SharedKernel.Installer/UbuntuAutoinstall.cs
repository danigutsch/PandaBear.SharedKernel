using System.Text.Json;
using SharedKernel.Results;

namespace SharedKernel.Installer;

/// <summary>Renders an Ubuntu installer seed from a trusted site template.</summary>
public static class UbuntuAutoinstall
{
    /// <summary>Public NoCloud user-data requesting interactive installation. It contains no account, target disk or commissioning values.</summary>
    public static string InteractiveSeed => "#cloud-config\nautoinstall:\n  version: 1\n  interactive-sections: [\"*\"]\n";

    /// <summary>Creates private NoCloud user-data for a confirmed target disk.</summary>
    /// <param name="template">The private site's autoinstall template.</param>
    /// <param name="host">Installation target and operator account.</param>
    /// <param name="commissioning">Per-installation confirmation and credentials.</param>
    /// <returns>Private user-data or a validation error without input values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> or <paramref name="commissioning"/> is null.</exception>
    public static Result<string> Render(string template, UbuntuHost host, UbuntuCommissioning commissioning)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(commissioning);
        if (!string.Equals(host.DiskSerial, commissioning.ConfirmedDiskSerial, StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(host.DiskSerial) || host.DiskSerial.AsSpan().IndexOfAny("*?[]") >= 0)
        {
            return SeedTemplate.Invalid("diskSerial", "Supply an exact disk serial matching the independent confirmation.");
        }

        if (!InstallerKey.TryRead(host.SshPublicKey, out _))
        {
            return SeedTemplate.Invalid("sshPublicKey", "Supply a valid Ed25519 public key.");
        }

        Dictionary<string, string> fields = new(StringComparer.Ordinal)
        {
            ["DISK_SERIAL"] = host.DiskSerial,
            ["HOSTNAME"] = host.Hostname,
            ["USERNAME"] = host.Username,
            ["SSH_PUBLIC_KEY"] = host.SshPublicKey,
            ["TEMPORARY_UNLOCK"] = commissioning.TemporaryUnlock,
            ["PASSWORD_HASH"] = commissioning.PasswordHash
        };
        foreach (var (name, value) in fields)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
            {
                return SeedTemplate.Invalid(name, "Installer values must be nonempty and contain no control characters.");
            }

            fields[name] = "\"" + JsonEncodedText.Encode(value).ToString() + "\"";
        }

        var rendered = SeedTemplate.Render(template, fields, yaml: true);
        return rendered.IsSuccess ? UbuntuDiskGuard.Insert(rendered.Value, host.DiskSerial) : rendered;
    }
}
