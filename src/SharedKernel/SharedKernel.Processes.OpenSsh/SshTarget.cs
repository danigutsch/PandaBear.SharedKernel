using System.Net;

namespace SharedKernel.Processes.OpenSsh;

/// <summary>Connection details for one Linux host whose public key was observed independently.</summary>
/// <param name="Address">The IP address at which the controller connects.</param>
/// <param name="Port">The SSH port at that address.</param>
/// <param name="User">The login account on the target.</param>
/// <param name="KnownHostsFile">Absolute path to the dedicated, independently obtained OpenSSH host key entry.</param>
/// <param name="IdentityFile">Absolute path to the controller's OpenSSH login identity.</param>
public sealed record SshTarget(IPAddress Address, int Port, string User, string KnownHostsFile, string IdentityFile)
{
    /// <inheritdoc />
    public override string ToString() => nameof(SshTarget);
}
