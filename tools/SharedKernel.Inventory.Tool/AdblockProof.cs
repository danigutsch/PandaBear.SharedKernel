using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Evidence that the declared allow names resolve and that blocking blocks, taken through the server's own resolver.</summary>
internal sealed class AdblockProof
{
    private AdblockProof()
    {
    }

    /// <summary>Gets the allow names that did not resolve to a routable answer.</summary>
    internal List<string> FailedNames { get; } = [];

    /// <summary>Gets the probe name when blocking is loaded and on but the probe still resolved normally.</summary>
    internal List<string> NotEnforced { get; } = [];

    /// <summary>Gets the declared URLs when blocking is on, no zone is loaded and no download has ever completed.</summary>
    internal List<string> NeverLoaded { get; } = [];

    /// <summary>Gets the declared URLs when blocking is on, no zone is loaded although a download cycle has completed.</summary>
    internal List<string> LoadedEmpty { get; } = [];

    /// <summary>Gets the answer of every allow name in declaration order.</summary>
    internal List<(string Name, AdblockAnswer Answer)> Allow { get; } = [];

    /// <summary>Gets the probe answer when a probe was asked.</summary>
    internal (string Name, AdblockAnswer Answer, bool Enforced)? Probe { get; private set; }

    /// <summary>Gets whether every proof held.</summary>
    internal bool Ok => FailedNames.Count == 0 && NotEnforced.Count == 0 && NeverLoaded.Count == 0 && LoadedEmpty.Count == 0;

    /// <summary>Resolves every allow name and, when blocking is declared with block lists, a known-blocked probe.</summary>
    /// <remarks>
    /// A zero loaded-zone count with blocking on is a fault, never an excuse for a download still in flight: the next-update stamp
    /// separates a URL that never produced a list from a cycle that loaded nothing. The window of a download belongs to <c>apply</c>,
    /// which waits for the download it forces.
    /// </remarks>
    internal static async Task<AdblockProof> Take(AdblockApi api, AdblockDeclaration site, AdblockState live, CancellationToken ct)
    {
        var proof = new AdblockProof();
        foreach (var name in site.Allow)
        {
            var answer = await api.Resolve(name, ct).ConfigureAwait(false);
            proof.Allow.Add((name, answer));
            if (!answer.Resolves)
            {
                proof.FailedNames.Add(name);
            }
        }

        if (site.Enabled && site.Urls.Count > 0)
        {
            var enforced = live.Enabled && live.Zones > 0;
            if (live.Enabled && live.Zones == 0)
            {
                (live.NeverDownloaded ? proof.NeverLoaded : proof.LoadedEmpty).AddRange(site.Urls);
            }

            var answer = await api.Resolve(site.Probe, ct).ConfigureAwait(false);

            // Assert a positive shape: a blocked name answers the sinkhole, so a routable address means blocking stopped.
            if (enforced && answer.Resolves)
            {
                proof.NotEnforced.Add(site.Probe);
            }

            proof.Probe = (site.Probe, answer, enforced);
        }

        return proof;
    }

    /// <summary>Renders the proof without any address data.</summary>
    internal JsonObject ToJson(string blockingType) => new()
    {
        ["ok"] = Ok,
        ["failed_fqdns"] = AdblockPlan.Names(FailedNames),
        ["blocking_not_enforced"] = AdblockPlan.Names(NotEnforced),
        ["block_lists_never_loaded"] = AdblockPlan.Names(NeverLoaded.Select(AdblockPlan.Display)),
        ["block_lists_empty"] = AdblockPlan.Names(LoadedEmpty.Select(AdblockPlan.Display)),
        ["allow_resolution"] = new JsonArray(Allow.Select(item => (JsonNode?)Answer(item.Name, item.Answer)).ToArray()),
        ["blocked_probe"] = Probe is { } probe ? Answer(probe.Name, probe.Answer, blockingType, probe.Enforced) : null
    };

    private static JsonObject Answer(string name, AdblockAnswer answer, string? blockingType = null, bool? enforced = null)
    {
        var result = new JsonObject { ["fqdn"] = name, ["rcode"] = answer.Rcode, ["answer_count"] = answer.Count, ["resolves"] = answer.Resolves };
        if (enforced is not null)
        {
            result["looks_blocked"] = answer.LooksBlocked(blockingType!);
            result["enforced"] = enforced;
        }

        return result;
    }
}
