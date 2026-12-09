using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>postgres tls mint</c> and <c>postgres tls verify</c>.</summary>
internal static class PostgresTlsCommandLine
{
    /// <summary>Creates the <c>postgres</c> command.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the system clock.</param>
    internal static Command Create(PostgresTlsOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = SmokeOptions.Site("Versioned declaration with the subject, the names and optionally the days of the identity.");

        var output = new Option<string>("--output") { Required = true, Description = "Directory that receives server.crt and server.key." };
        var rotate = new Option<bool>("--rotate") { Description = "Replace existing server.crt and server.key. Without it, minting refuses when either exists." };
        var mint = new Command("mint", "Mint one P-256 key and its self-signed certificate, write them as files and prove them. Prints no key material.") { site, output, rotate };
        mint.SetAction((parsed, ct) => worker.Mint(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(output), parsed.GetValue(rotate), ct));

        var material = new Option<string>("--material") { Required = true, Description = "Directory that holds server.crt and server.key." };
        var verify = new Command("verify", "Read-only: prove that the key and certificate are one identity that is valid, covers the declared names and can be pinned. Exits 1 when anything fails.") { site, material };
        verify.SetAction((parsed, ct) => worker.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(material), ct));

        var tls = new Command("tls", "Mint and verify the TLS identity that a PostgreSQL primary serves and a standby pins.") { mint, verify };
        return new Command("postgres", "Operate PostgreSQL pairs.") { tls };
    }
}
