namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Makes a synthetic host that uses every setting.</summary>
internal static class TrialSshHost
{
    /// <summary>Creates the host, with two keys of which one is named twice.</summary>
    public static SshHost Create() => new()
    {
        Alias = "trial",
        HostKeyAlias = "Trial-Key",
        IdentityFile = "id_example",
        Ed25519HostKeys = [SshKeys.Ed25519(2), SshKeys.Ed25519(1), SshKeys.Ed25519(1)],
        HostName = "fixture.example.invalid",
        User = "example",
        Port = 2222,
        ServerAliveInterval = 30,
        ServerAliveCountMax = 3,
    };
}
