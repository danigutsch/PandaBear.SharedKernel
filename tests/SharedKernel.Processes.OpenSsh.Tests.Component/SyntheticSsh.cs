using System.Net;
using SharedKernel.Testing;

namespace SharedKernel.Processes.OpenSsh.Tests.Component;

/// <summary>Supplies synthetic OpenSSH client inputs.</summary>
internal static class SyntheticSsh
{
    /// <summary>A deterministic, public-format-only Ed25519 test key.</summary>
    internal const string PublicKey = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8g";

    /// <summary>Creates synthetic IPv6 trust and identity references.</summary>
    internal static async Task<SshTarget> Target(TemporaryDirectory root, CancellationToken token)
    {
        var pin = Path.Combine(root.Path, "dedicated-host");
        var identity = Path.Combine(root.Path, "identity");
        await File.WriteAllTextAsync(pin, "::1 " + PublicKey, token);
        await File.WriteAllTextAsync(identity, "synthetic path only", token);
        return new SshTarget(IPAddress.IPv6Loopback, 22, "tester", pin, identity);
    }
}
