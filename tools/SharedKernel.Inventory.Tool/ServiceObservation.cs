using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Observed guest ownership, project members, image and health differences for a single host.</summary>
/// <param name="Digest">Applied artifact digest or a dash before deployment.</param>
/// <param name="Credentials">Previously accepted encrypted credential provenance.</param>
/// <param name="Containers">Project service names and observed container IDs.</param>
/// <param name="Changes">Bounded differences for the selected project.</param>
/// <param name="Recreate">Declared services whose live configuration requires reconciliation.</param>
/// <param name="ExtraMembers">Whether a service needs a separate removal or relocation.</param>
internal sealed record ServiceObservation(string Digest, string Credentials, IReadOnlyDictionary<string, string> Containers, IReadOnlyList<string> Changes, IReadOnlyList<string> Recreate, bool ExtraMembers)
{
    /// <summary>Gets the compare-and-set token for an interrupted or unfinished attempt.</summary>
    internal string Pending { get; init; } = "-";

    /// <summary>Reads the guest state, Native Docker configuration and independent Forgejo endpoint.</summary>
    internal static async Task<Result<ServiceObservation>> Read(InventoryHost host, IProcessRunner observer, ServiceInputs inputs, InventoryService[] services, CancellationToken token, string? checkingAttempt = null)
    {
        var management = host.Management!;
        var layout = ServiceGuest.Layout(services);
        var state = await ServiceGuest.Read(observer, "/bin/sh", ["-eu", "-c", GuestServiceFiles.Observe, "observe", management.StateRoot, host.Id, management.Project, .. layout], token).ConfigureAwait(false);
        if (state.IsFailure || GuestDeploymentState.Parse(state.Value) is not { } accepted)
        {
            return Result.Error<ServiceObservation>("The guest deployment state or data directories do not match the selected host's ownership.");
        }

        var members = await Members(observer, management.Project, token).ConfigureAwait(false);
        if (members.IsFailure)
        {
            return Result<ServiceObservation>.FromError(members.ErrorDetails);
        }

        var containers = members.Value;
        List<string> changes = [];
        List<string> recreate = [];
        var assets = await new ServiceAssets(inputs.Assets).Ready(observer, management.StateRoot, token).ConfigureAwait(false);
        if (assets.IsFailure)
        {
            return Result<ServiceObservation>.FromError(assets.ErrorDetails);
        }

        if (!assets.Value)
        {
            changes.Add("install approved service configuration files");
        }

        if (checkingAttempt is null)
        {
            changes.AddRange(accepted.Differences(inputs, services));
        }
        else if (accepted.Pending != checkingAttempt)
        {
            return Result.Error<ServiceObservation>("A different deployment superseded the attempt before independent readback.");
        }

        var active = ServiceMember.Active(services).ToArray();
        var extra = containers.Keys.Except(active.Select(member => member.Name), StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        changes.AddRange(extra.Select(static name => "review removal or relocation of service " + name));

        foreach (var member in active)
        {
            if (!containers.TryGetValue(member.Name, out var container))
            {
                changes.Add("start service " + member.Name);
                continue;
            }

            var (difference, repair) = await Compare(observer, host, member, container, inputs.Images[member.Name], token).ConfigureAwait(false);
            if (difference is not null)
            {
                changes.Add(difference);
            }

            if (repair)
            {
                recreate.Add(member.Name);
            }
        }

        return Result.Ok(new ServiceObservation(accepted.Digest, accepted.Credentials, containers, changes, recreate, extra.Length != 0) { Pending = accepted.Pending });
    }

    private static async Task<Result<IReadOnlyDictionary<string, string>>> Members(IProcessRunner observer, string project, CancellationToken token)
    {
        var members = await ServiceGuest.Read(observer, "/usr/bin/docker", ["ps", "-a", "--filter", "label=com.docker.compose.project=" + project, "--format", "{{.ID}}|{{.Label \"com.docker.compose.service\"}}"], token).ConfigureAwait(false);
        if (members.IsFailure)
        {
            return Result<IReadOnlyDictionary<string, string>>.FromError(members.ErrorDetails);
        }

        Dictionary<string, string> containers = new(StringComparer.Ordinal);
        foreach (var member in members.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (member.Split('|') is not [var id, var name] || id.Length is < 12 or > 64 || !id.All(char.IsAsciiHexDigit)
                || name.Length is 0 or > 63 || !name.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_') || !containers.TryAdd(name, id))
            {
                return Result.Error<IReadOnlyDictionary<string, string>>("The guest reported ambiguous Compose project membership.");
            }
        }

        return Result.Ok<IReadOnlyDictionary<string, string>>(containers);
    }

    private static async Task<(string? Difference, bool Recreate)> Compare(IProcessRunner observer, InventoryHost host, ServiceMember member, string container, string expected, CancellationToken token)
    {
        if (!await MatchesContainer(observer, host, member, container, expected, token).ConfigureAwait(false))
        {
            return ("reconcile service " + member.Name, true);
        }

        if (member.Owner is AuthentikService identity && member.Name == identity.Id)
        {
            var ready = await GuestIdentityReadback.Check(observer, host, identity, token).ConfigureAwait(false);
            return (ready ? null : "restore OIDC discovery for " + identity.Id, false);
        }

        var difference = await Readiness(observer, host, member.Owner, container, token).ConfigureAwait(false);
        return (difference, difference is not null && member.Owner is SyncthingService);
    }

    private static async Task<bool> MatchesContainer(IProcessRunner observer, InventoryHost host, ServiceMember member, string container, string expected, CancellationToken token)
    {
        var properties = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{.Config.Image}}|{{.Image}}|{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}|{{.HostConfig.RestartPolicy.Name}}", container], token).ConfigureAwait(false);
        var image = await ServiceGuest.Read(observer, "/usr/bin/docker", ["image", "inspect", "--format", "{{.Id}}", expected], token).ConfigureAwait(false);
        if (properties.IsFailure || image.IsFailure || properties.Value.Split('|') is not [var reference, var actual, "running", var health, "unless-stopped"]
            || reference != expected || string.IsNullOrEmpty(actual) || actual != image.Value)
        {
            return false;
        }

        var expectedHealth = member.Owner is VictoriaLogsService ? string.Empty : "healthy";
        return health == expectedHealth && await ServiceRuntime.Matches(observer, host, member.Owner, container, token, member.Name).ConfigureAwait(false);
    }

    private static async Task<string?> Readiness(IProcessRunner observer, InventoryHost host, InventoryService service, string container, CancellationToken token)
        => service switch
        {
            ForgejoService forge => await ForgejoReady(observer, host, forge, token).ConfigureAwait(false) ? null : "restore Forgejo API readiness for " + service.Id,
            SyncthingService sync => await SyncthingReadback.Check(observer, sync, container, token).ConfigureAwait(false) ? null : "restore Syncthing control settings for " + service.Id,
            RestServerService rest => await RestServerReadback.Check(observer, host, rest, container, token).ConfigureAwait(false) ? null : "restore protected REST repository readiness for " + service.Id,
            VictoriaMetricsService or VictoriaLogsService => await TelemetryReadback.Check(observer, host, service, container, token).ConfigureAwait(false) ? null : "restore telemetry API readiness for " + service.Id,
            _ => null,
        };

    private static async Task<bool> ForgejoReady(IProcessRunner observer, InventoryHost host, ForgejoService forge, CancellationToken token)
    {
        var ip = host.Addresses.Single(entry => entry.NetworkId == forge.HttpNetwork).Value;
        var url = new UriBuilder("http", ip, forge.HttpPort, "api/v1/version").Uri.AbsoluteUri;
        var response = await ServiceGuest.Read(observer, "/usr/bin/curl", ["--noproxy", "*", "--fail", "--silent", "--max-time", "10", url], token).ConfigureAwait(false);
        return response.IsSuccess && VersionAvailable(response.Value);
    }

    private static bool VersionAvailable(string response)
    {
        try
        {
            using var json = JsonDocument.Parse(response);
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("version", out var version)
                && version.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(version.GetString());
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
