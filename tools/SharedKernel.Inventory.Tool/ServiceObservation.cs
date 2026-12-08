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
    /// <summary>Reads the guest state, Native Docker configuration and independent Forgejo endpoint.</summary>
    internal static async Task<Result<ServiceObservation>> Read(InventoryHost host, IProcessRunner observer, ServiceInputs inputs, InventoryService[] services, CancellationToken token)
    {
        var management = host.Management!;
        var layout = ServiceGuest.Layout(services);
        var state = await ServiceGuest.Read(observer, "/bin/sh", ["-eu", "-c", GuestServiceFiles.Observe, "observe", management.StateRoot, host.Id, management.Project, .. layout], token).ConfigureAwait(false);
        if (state.IsFailure || state.Value.Split('\n') is not [var digest, var credentials])
        {
            return Result.Error<ServiceObservation>("The guest deployment state or data directories do not match the selected host's ownership.");
        }

        var members = await ServiceGuest.Read(observer, "/usr/bin/docker", ["ps", "-a", "--filter", "label=com.docker.compose.project=" + management.Project, "--format", "{{.ID}}|{{.Label \"com.docker.compose.service\"}}"], token).ConfigureAwait(false);
        if (members.IsFailure)
        {
            return Result<ServiceObservation>.FromError(members.ErrorDetails);
        }

        Dictionary<string, string> containers = new(StringComparer.Ordinal);
        foreach (var member in members.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (member.Split('|') is not [var id, var name] || id.Length is < 12 or > 64 || !id.All(char.IsAsciiHexDigit)
                || name.Length is 0 or > 63 || !name.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_') || !containers.TryAdd(name, id))
            {
                return Result.Error<ServiceObservation>("The guest reported ambiguous Compose project membership.");
            }
        }

        List<string> changes = [];
        List<string> recreate = [];
        if (digest != inputs.Digest)
        {
            changes.Add("apply reviewed Compose artifact " + inputs.Digest);
        }

        if (credentials != "-" && credentials != inputs.Credentials)
        {
            changes.Add("verify changed database credentials before apply");
        }

        var extra = false;
        foreach (var name in containers.Keys.Except(inputs.Images.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            extra = true;
            changes.Add("review removal or relocation of service " + name);
        }

        foreach (var service in services)
        {
            if (!containers.TryGetValue(service.Id, out var container))
            {
                changes.Add("start service " + service.Id);
                continue;
            }

            var properties = await ServiceGuest.Read(observer, "/usr/bin/docker", ["inspect", "--format", "{{.Config.Image}}|{{.Image}}|{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}|{{.HostConfig.RestartPolicy.Name}}", container], token).ConfigureAwait(false);
            var expected = inputs.Images[service.Id];
            var image = await ServiceGuest.Read(observer, "/usr/bin/docker", ["image", "inspect", "--format", "{{.Id}}", expected], token).ConfigureAwait(false);
            if (properties.IsFailure || image.IsFailure || properties.Value.Split('|') is not [var reference, var actual, "running", "healthy", "unless-stopped"] || reference != expected || actual != image.Value
                || !await ServiceRuntime.Matches(observer, host, service, container, token).ConfigureAwait(false))
            {
                changes.Add("reconcile service " + service.Id);
                recreate.Add(service.Id);
                continue;
            }

            if (service is ForgejoService forge)
            {
                var ip = host.Addresses.Single(entry => entry.NetworkId == forge.HttpNetwork).Value;
                var url = new UriBuilder("http", ip, forge.HttpPort, "api/v1/version").Uri.AbsoluteUri;
                var response = await ServiceGuest.Read(observer, "/usr/bin/curl", ["--noproxy", "*", "--fail", "--silent", "--max-time", "10", url], token).ConfigureAwait(false);
                if (response.IsFailure || !VersionAvailable(response.Value))
                {
                    changes.Add("restore Forgejo API readiness for " + forge.Id);
                }
            }
        }

        return Result.Ok(new ServiceObservation(digest, credentials, containers, changes, recreate, extra));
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
