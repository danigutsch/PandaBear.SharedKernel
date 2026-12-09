using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates operator commands for the protected document archive.</summary>
internal static class PaperlessCommandLine
{
    /// <summary>Verifies one independently retained original using the selected site's API.</summary>
    internal static Command Create(Func<string, SecretRef, string, CancellationToken, Task<Result<SecretBytes>>>? readToken = null, Func<HttpMessageHandler>? handler = null)
    {
        var root = new ProtectedSiteCommand<PaperlessService>("documents", "Observe the declared document archive through its published origin.",
            "Verify the protected original against the site's byte count and SHA-256.", "Protected original document length and SHA-256 verified.",
            service => service.Library.Readback.TokenSecret, PaperlessReadback.Check).Create(readToken, handler);
        root.Add(PaperlessExportCommand.Create());
        return root;
    }
}
