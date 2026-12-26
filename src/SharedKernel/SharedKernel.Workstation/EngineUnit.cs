using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// The systemd user unit that offers the engine at the loopback address. Its first line has the digest of the rest, so a unit that someone
/// changed by hand is recognized and never replaced.
/// </summary>
internal static class EngineUnit
{
    /// <summary>The name of the unit.</summary>
    public const string Name = "sharedkernel-engine.service";

    private const string Header = "# Written by SharedKernel.Workstation. SHA-256 of the following lines: ";

    /// <summary>
    /// Returns the unit of a declaration. It accepts only TLS 1.2 or later, only at <c>127.0.0.1</c>, and only from a client whose
    /// certificate the installed authority issued for the declared name.
    /// </summary>
    public static string Text(EngineDeclaration declaration)
    {
        var body = string.Create(CultureInfo.InvariantCulture, $"""
            [Unit]
            Description=Container engine at the loopback address with mutual TLS
            Requires=podman.socket
            After=podman.socket

            [Service]
            Type=exec
            WorkingDirectory=%h/.config/sharedkernel-workstation/engine
            ExecStart=/usr/bin/socat OPENSSL-LISTEN:{declaration.Port},pf=ip4,bind=127.0.0.1,reuseaddr,fork,cert=server.pem,key=server-key.pem,cafile=ca.pem,verify=1,commonname={declaration.ClientName},min-proto-version=TLS1.2 UNIX-CONNECT:%t/podman/podman.sock
            Restart=on-failure
            RestartSec=5
            NoNewPrivileges=yes
            UMask=0077

            [Install]
            WantedBy=default.target

            """).ReplaceLineEndings("\n");
        return Header + Digest(body) + "\n" + body;
    }

    /// <summary>Reports whether a unit file is one that <see cref="Text"/> returned, for this or another declaration.</summary>
    public static bool IsWritten(string content)
    {
        var end = content.IndexOf('\n', StringComparison.Ordinal);
        return end >= 0 && content[..end] == Header + Digest(content[(end + 1)..]);
    }

    /// <summary>Returns the SHA-256 digest of a text as lowercase hexadecimal digits.</summary>
    public static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
