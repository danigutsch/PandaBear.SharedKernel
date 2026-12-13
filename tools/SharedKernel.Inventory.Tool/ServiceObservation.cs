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

    /// <summary>Reads the guest state, the native Docker configuration and each service through its own endpoint.</summary>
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

        var active = DeployedService.Active(services).SelectMany(service => service.Processes, (service, process) => (Service: service, Process: process)).ToArray();
        var extra = containers.Keys.Except(active.Select(member => member.Process), StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        changes.AddRange(extra.Select(static name => "review removal or relocation of service " + name));

        foreach (var (service, process) in active)
        {
            if (!containers.TryGetValue(process, out var container))
            {
                changes.Add("start service " + process);
                continue;
            }

            var (difference, repair) = await Compare(observer, host, service, process, container, inputs.Images[process], token).ConfigureAwait(false);
            if (difference is not null)
            {
                changes.Add(difference);
            }

            if (repair)
            {
                recreate.Add(process);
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

    private static async Task<(string? Difference, bool Recreate)> Compare(IProcessRunner observer, InventoryHost host, DeployedService service, string process, string container, string expected, CancellationToken token)
    {
        if (!await MatchesContainer(observer, host, service, process, container, expected, token).ConfigureAwait(false))
        {
            return ("reconcile service " + process, true);
        }

        var difference = await service.Unready(observer, host, process, container, token).ConfigureAwait(false);
        return (difference, difference is not null && service.RecreatesWhenUnready);
    }

    private static async Task<bool> MatchesContainer(IProcessRunner observer, InventoryHost host, DeployedService service, string process, string container, string expected, CancellationToken token)
    {
        var properties = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{.Config.Image}}|{{.Image}}|{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}|{{.HostConfig.RestartPolicy.Name}}", container], token).ConfigureAwait(false);
        var image = await ServiceGuest.Read(observer, "/usr/bin/docker", ["image", "inspect", "--format", "{{.Id}}", expected], token).ConfigureAwait(false);
        if (properties.IsFailure || image.IsFailure || properties.Value.Split('|') is not [var reference, var actual, "running", var health, "unless-stopped"]
            || reference != expected || string.IsNullOrEmpty(actual) || actual != image.Value)
        {
            return false;
        }

        return health == service.Health && await ServiceRuntime.Matches(observer, host, service, process, container, token).ConfigureAwait(false);
    }
}
