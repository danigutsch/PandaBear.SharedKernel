namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the certificate check of one healthy endpoint whose renewer log has the given text.</summary>
internal static class EndpointRenewerHarness
{
    /// <summary>The declaration fragment that names the renewer log.</summary>
    internal const string RenewerFile = "\n      renewerLog:\n        file: logs/renewer.log";

    /// <summary>The declared renewer log with the fragments that these tests judge by.</summary>
    internal const string Renewer = RenewerFile + "\n        decisions: [server responded with a certificate, \": no renewal.\", renewal is not needed]\n        errors: [not found, permission denied, no such file]";

    /// <summary>Serves a healthy certificate, writes <paramref name="log"/> as the renewer log and runs the check.</summary>
    /// <param name="log">The renewer log.</param>
    internal static async Task<(int ExitCode, string Output)> Run(string log)
    {
        using var f = new EndpointsFixture();
        using var pki = new EndpointPki("Lab CA", f.Now);
        using var server = new TlsEndpoint(pki.Issue(f.Now.AddDays(-1), f.Now.AddDays(80), "app.example.test"));
        f.Write("pki/ca.pem", pki.AuthorityPem);
        f.Write("logs/renewer.log", log);
        return await f.Run("certificates", EndpointDeclarations.Certificate(server.Port, extra: Renewer));
    }
}
