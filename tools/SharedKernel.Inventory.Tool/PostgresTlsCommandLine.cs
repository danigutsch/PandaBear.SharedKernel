using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>postgres tls mint</c> and <c>postgres tls verify</c>.</summary>
internal static class PostgresTlsCommandLine
{
    /// <summary>Creates the <c>postgres</c> command.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the system clock.</param>
    public static Command Create(PostgresTlsOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Versioned declaration with the subject, the names and optionally the days of the identity.");

        var output = new Option<string>("--output") { Description = "Directory that receives server.crt and server.key. Give this, the two --store options or both." };
        var storeCertificate = new Option<string>("--store-certificate") { Description = "'<file>#<key path>' of an existing encrypted file under the --credentials directory that receives the certificate. Needs --store-key, the same file and --credentials-identity." };
        var storeKey = new Option<string>("--store-key") { Description = "'<file>#<key path>' of the same encrypted file that receives the private key. Both keys are set in one atomic replacement." };
        var rotate = new Option<bool>("--rotate") { Description = "Replace existing server.crt and server.key. Without it, minting refuses when either exists." };
        var mint = new Command("mint", "Mint one P-256 key and its self-signed certificate, write them as files and prove them. Prints no key material.") { site, output, storeCertificate, storeKey, rotate };
        mint.SetAction(async (parsed, ct) => await worker.Mint(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(output), parsed.GetValue(storeCertificate), parsed.GetValue(storeKey), parsed.GetValue(rotate), ct).ConfigureAwait(false));

        var material = new Option<string>("--material") { Description = "Directory that holds server.crt and server.key. Give this or the two --from-store options." };
        var fromCertificate = new Option<string>("--from-store-certificate") { Description = "'<file>#<key path>' of an encrypted file under the --credentials directory that holds the certificate. Needs --from-store-key and --credentials-identity; nothing is written to disk." };
        var fromKey = new Option<string>("--from-store-key") { Description = "'<file>#<key path>' of the same encrypted file that holds the private key." };
        var verify = new Command("verify", "Read-only: prove that the key and certificate are one identity that is valid, covers the declared names and can be pinned. Exits 1 when anything fails.") { site, material, fromCertificate, fromKey };
        verify.SetAction(async (parsed, ct) => await worker.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(material), parsed.GetValue(fromCertificate), parsed.GetValue(fromKey), ct).ConfigureAwait(false));

        var tls = new Command("tls", "Mint and verify the TLS identity that a PostgreSQL primary serves and a standby pins.") { mint, verify };
        return new Command("postgres", "Operate PostgreSQL pairs.") { tls };
    }
}
