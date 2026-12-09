using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares a declared blocking policy with one server and lists what <c>apply</c> would change.</summary>
internal sealed class AdblockPlan
{
    private readonly AdblockDeclaration site;

    private AdblockPlan(AdblockDeclaration site, AdblockState live)
    {
        this.site = site;
        Live = live;
        var urls = Compare(site.Urls, live.Urls);
        var bypass = Compare(site.Bypass, live.Bypass);
        Allow = Compare(site.Allow, live.Allowed);
        Block = Compare(site.Block, live.Blocked);
        Urls = urls;
        Bypass = bypass;
        var typeDiffers = live.Type.Length > 0 && live.Type != site.BlockingType;
        Fields = [.. new[]
        {
            (site.Enabled != live.Enabled, "enableBlocking"), (urls.Missing.Count + urls.Unmanaged.Count > 0, "blockListUrls"),
            (typeDiffers, "blockingType"), (bypass.Missing.Count + bypass.Unmanaged.Count > 0, "blockingBypassList")
        }.Where(item => item.Item1).Select(item => item.Item2)];

        // A bypass entry exempts a client from blocking, so an undeclared one is drift in every posture, like an undeclared URL.
        AddDrift("unexpected_blocklist_urls", urls.Unmanaged.Select(Display), urls.Unmanaged.Count > 0);
        AddDrift("unexpected_blocking_bypass_entries", bypass.Unmanaged, bypass.Unmanaged.Count > 0);
        if (site.Enabled)
        {
            AddDrift("blocking_type_mismatch", [$"expected: {site.BlockingType}", $"actual: {live.Type}"], typeDiffers);
            AddDrift("missing_blocking_bypass_entries", bypass.Missing, bypass.Missing.Count > 0);
            AddDrift("blocking_disabled_live", [], !live.Enabled);
            AddDrift("missing_blocklist_urls", urls.Missing.Select(Display), urls.Missing.Count > 0);
            AddDrift("missing_allow_fqdns", Allow.Missing, Allow.Missing.Count > 0);
            AddDrift("missing_block_fqdns", Block.Missing, Block.Missing.Count > 0);
        }
    }

    /// <summary>Gets the observed server state.</summary>
    internal AdblockState Live { get; }

    /// <summary>Gets the block-list URL comparison.</summary>
    internal AdblockComparison Urls { get; }

    /// <summary>Gets the bypass entry comparison.</summary>
    internal AdblockComparison Bypass { get; }

    /// <summary>Gets the allowed-zone comparison.</summary>
    internal AdblockComparison Allow { get; }

    /// <summary>Gets the blocked-zone comparison.</summary>
    internal AdblockComparison Block { get; }

    /// <summary>Gets the differences that fail verification.</summary>
    internal List<AdblockDrift> Drift { get; } = [];

    /// <summary>Gets the native setting names that <c>apply</c> would send.</summary>
    internal IReadOnlyList<string> Fields { get; }

    /// <summary>Gets whether the settings need to be sent.</summary>
    internal bool SettingsChange => Fields.Count > 0;

    /// <summary>Gets whether a block-list download is forced: blocking is declared with lists and either the settings change or no list is loaded yet.</summary>
    /// <remarks>An interrupted earlier run can leave the settings applied and nothing loaded; the retry must still start the download.</remarks>
    internal bool Download => site.Enabled && site.Urls.Count > 0 && (SettingsChange || Live.Zones == 0);

    /// <summary>Gets whether the live state has no drift that fails verification.</summary>
    internal bool Compliant => Drift.Count == 0;

    /// <summary>Gets the number of changes <c>apply</c> would make.</summary>
    internal int Changes => (SettingsChange ? 1 : 0) + Allow.Missing.Count + Block.Missing.Count + (Download ? 1 : 0);

    /// <summary>Compares the declaration with the state of one server.</summary>
    internal static AdblockPlan Create(AdblockDeclaration site, AdblockState live) => new(site, live);

    /// <summary>Renders the changes <c>apply</c> would make in execution order.</summary>
    internal JsonArray Actions()
    {
        var actions = new List<JsonNode?>();
        if (SettingsChange)
        {
            actions.Add(new JsonObject
            {
                ["action"] = "set_blocking_settings",
                ["fields"] = Names(Fields),
                ["enable_blocking"] = site.Enabled,
                ["blocking_type"] = site.BlockingType,
                ["add_blocklist_urls"] = Names(Urls.Missing.Select(Display)),
                ["remove_blocklist_urls"] = Names(Urls.Unmanaged.Select(Display)),
                ["add_bypass_entries"] = Names(Bypass.Missing),
                ["remove_bypass_entries"] = Names(Bypass.Unmanaged)
            });
        }

        foreach (var name in Allow.Missing)
        {
            actions.Add(new JsonObject { ["action"] = "add_allowed_domain", ["fqdn"] = name });
        }

        foreach (var name in Block.Missing)
        {
            actions.Add(new JsonObject { ["action"] = "add_blocked_domain", ["fqdn"] = name });
        }

        if (Download)
        {
            actions.Add(new JsonObject { ["action"] = "force_update_block_lists" });
        }

        return new(actions.ToArray());
    }

    /// <summary>Renders names as a JSON array of strings.</summary>
    internal static JsonArray Names(IEnumerable<string> values) => new(values.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());

    /// <summary>Hides credentials and tokens a URL may carry: the query is replaced by a marker and user information is never printed.</summary>
    internal static string Display(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Path) + (uri.Query.Length > 0 ? "?<query omitted>" : "") : "<unparseable url>";

    private void AddDrift(string kind, IEnumerable<string> values, bool present)
    {
        if (present)
        {
            Drift.Add(new(kind, [.. values]));
        }
    }

    private static AdblockComparison Compare(IReadOnlyList<string> desired, IReadOnlyList<string> live)
        => new([.. desired.Except(live, StringComparer.Ordinal).Order(StringComparer.Ordinal)], [.. live.Except(desired, StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            [.. desired.Intersect(live, StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
}
