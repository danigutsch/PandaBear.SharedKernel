using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Provides explicit verification of an initialized identity provider.</summary>
internal static class IdentityCommandLine
{
    /// <summary>Creates read-only commission verification using the site's selected HTTPS or loopback origin.</summary>
    internal static Command Create(Func<string, SecretRef, string, CancellationToken, Task<Result<SecretBytes>>>? readToken = null, Func<HttpMessageHandler>? handler = null) =>
        new ProtectedSiteCommand<AuthentikService>("identity", "Observe the declared identity provider through its published origin.",
            "Verify the operator's token, discovery and the declared authorization-code clients.", "Operator identity, issuer discovery and authorization-code clients verified.",
            service => service.Identity.Bindings.Single(binding => binding.Variable == "AK_ADMIN_TOKEN").Password.Secret, AuthentikReadback.Check).Create(readToken, handler ?? AuthentikReadback.OpenHandler);
}
