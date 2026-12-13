using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Last accepted deployment and any later attempt still awaiting independent readback.</summary>
/// <param name="Digest">Accepted Compose digest.</param>
/// <param name="Credentials">Accepted encrypted input fingerprint.</param>
/// <param name="Pending">Unique in-flight attempt and its intended inputs.</param>
/// <param name="Verified">Pair of inputs confirmed by post-deployment checks.</param>
internal sealed record GuestDeploymentState(string Digest, string Credentials, string Pending, string Verified)
{
    /// <summary>Decodes the guest state observed before touching its project.</summary>
    internal static GuestDeploymentState? Parse(string text) => text.Split('\n') switch
    {
        [var digest, var credentials, var pending, var verified] => new(digest, credentials, pending, verified),
        [var digest, var credentials] => new(digest, credentials, "-", "-"),
        _ => null
    };

    /// <summary>Reports differences in accepted inputs, including interrupted commissioning on an otherwise healthy host.</summary>
    internal IEnumerable<string> Differences(ServiceInputs inputs, InventoryService[] services)
    {
        var active = DeployedService.Active(services).ToArray();
        if (Pending != "-" || (Digest == inputs.Digest && Verified != inputs.Digest + ":" + inputs.Credentials
            && (active.Any(static service => service.HasProtectedRead) || DeployedService.Replicas(services).Count != 0)))
        {
            yield return "finish independent service readback";
        }

        if (Digest != inputs.Digest)
        {
            yield return "apply reviewed Compose artifact " + inputs.Digest;
        }

        if (Credentials != "-" && Credentials != inputs.Credentials)
        {
            yield return active.Any(static service => service.DatabaseProcess is not null) ? "verify changed database credentials before apply" : "apply changed service credentials";
        }
    }
}
