using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Checks every policy entry against the observed app it names: the declared exposure statement, then the addresses that the app's own values publish
/// on, or for a host-networked app the pin that its file applies. The direction declared but not observed; <see cref="AppAccessCoverage"/> walks the other.
/// </summary>
internal sealed class AppPolicyCheck(AppAccessDeclaration declaration, AppAccessObservation observation, AppPinCheck pins)
{
    /// <summary>Returns one verdict for each policy entry, in declaration order.</summary>
    public async Task<IReadOnlyList<SmokeVerdict>> Run(CancellationToken ct)
    {
        var verdicts = new List<SmokeVerdict>();
        foreach (var (name, node) in declaration.Policy)
        {
            verdicts.Add(await Entry(name, node, ct).ConfigureAwait(false));
        }

        return verdicts;
    }

    private async Task<SmokeVerdict> Entry(string name, JsonNode? node, CancellationToken ct)
    {
        if (node is not JsonObject entry)
        {
            return SmokeVerdict.Fail($"policy {name}: policy entry is not a mapping");
        }

        var app = PolicyNodes.Text(PolicyNodes.Get(entry, "app"));
        var label = $"policy {name}: app={app ?? "<none>"}";
        var early = string.IsNullOrEmpty(app) ? "app must be a non-empty string" : declaration.Services.Violation(entry);
        if (early is not null)
        {
            return SmokeVerdict.Fail($"{label}: {early}");
        }

        if (!observation.Values.TryGetValue(app!, out var values))
        {
            return SmokeVerdict.Fail($"{label}: app {app} not found in the observed apps");
        }

        return PolicyNodes.Truthy(PolicyNodes.Get(values, declaration.Schema.HostNetwork))
            ? await HostNetwork(label, entry, app!, ct).ConfigureAwait(false)
            : Published(label, entry, values);
    }

    // Host networking binds host interfaces directly: the app's published-address settings are ignored, so a path to one would be a green check over an
    // unpinned listener. Such an app declares the pin that its own file applies, and that pin is read.
    private async Task<SmokeVerdict> HostNetwork(string label, JsonObject entry, string app, CancellationToken ct)
    {
        if (PolicyNodes.Get(entry, "path") is not null)
        {
            return SmokeVerdict.Fail($"{label}: app {app} runs on the host network, so its published addresses are not applied; declare pinnedBy (file and env or arg) instead of path");
        }

        var everyAddress = PolicyNodes.Get(entry, "everyAddressReason");
        if (PolicyNodes.Truthy(everyAddress))
        {
            // WHY: a listener that must answer on every address is declared, not omitted, so that it is a decision on the page and not an absence nobody notices.
            return PolicyNodes.Stated(everyAddress)
                ? SmokeVerdict.Pass($"{label} host network, every address by declared design{Statement(entry)}")
                : SmokeVerdict.Fail($"{label}: everyAddressReason needs a reason");
        }

        var pin = await pins.Check(PolicyNodes.Get(entry, "pinnedBy"), app, ct).ConfigureAwait(false);
        return pin.Error is null
            ? SmokeVerdict.Pass($"{label} host network, pinned to {pin.Actual ?? "a value that is not shown"}{Statement(entry)}")
            : SmokeVerdict.Fail($"{label}: {pin.Error}");
    }

    private static SmokeVerdict Published(string label, JsonObject entry, JsonObject values)
    {
        var path = PolicyPath.Parse(PolicyNodes.Get(entry, "path"));
        if (path is null)
        {
            return SmokeVerdict.Fail($"{label}: path must be a list of names and indexes");
        }

        if (PolicyNodes.Get(entry, "expect") is not JsonArray expected)
        {
            return SmokeVerdict.Fail($"{label} path={PolicyPath.Dotted(path)}: expect must be a list");
        }

        var where = $"{label} path={PolicyPath.Dotted(path)}";
        var (actual, error) = PolicyPath.Walk(values, path);
        if (error is not null)
        {
            return SmokeVerdict.Fail($"{where}: {error}");
        }

        if (actual is not JsonArray)
        {
            return SmokeVerdict.Fail($"{where}: the resolved addresses value is not a list");
        }

        return JsonNode.DeepEquals(actual, expected)
            ? SmokeVerdict.Pass($"{where} addresses={AddressText.List(actual)}{Statement(entry)}")
            : SmokeVerdict.Fail($"{where}: address mismatch, actual={AddressText.List(actual)} expected={AddressText.List(expected)}");
    }

    private static string Statement(JsonObject entry)
        => $" remoteHumanAccess={Shown(PolicyNodes.Get(entry, "remoteHumanAccess"))} publicIngress={Shown(PolicyNodes.Get(entry, "publicIngress"))}";

    private static string Shown(JsonNode? node) => PolicyNodes.Text(node) is { Length: <= 40 } text && text.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-') ? text : "<unstated>";
}
