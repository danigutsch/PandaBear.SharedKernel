using System.CommandLine;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, reconciles and verifies the four native onboarding steps and the declared location.</summary>
internal sealed class HomeAssistantOnboarding(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null,
    Func<HomeAssistantSite, string, bool, CancellationToken, Task>? confirmOwner = null)
{
    private readonly Func<HttpMessageHandler> transport = openTransport ?? DnsRecordOperator.Transport;

    /// <summary>Registers the normal CLI commands for owner and location reconciliation.</summary>
    internal static void AddCommands(Command root, HomeAssistantOnboarding? controller = null)
    {
        var operation = controller ?? new();
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned owner, credential reference and core location declaration." };
            var command = new Command(verb, verb == "apply" ? "Complete pending onboarding and verify the applied location." : "Read onboarding and compare the authenticated core configuration.") { site };
            command.SetAction(async (args, ct) => await operation.Run(args.InvocationConfiguration, verb, args.GetRequiredValue(site), ct).ConfigureAwait(false));
            root.Subcommands.Add(command);
        }
    }

    private async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        HomeAssistantSite site;
        try
        { site = await HomeAssistantSite.Read(path, ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            await io.Error.WriteLineAsync("Invalid Home Assistant site declaration.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            var password = (readSecret ?? Environment.GetEnvironmentVariable)(site.PasswordRef);
            if (string.IsNullOrEmpty(password))
            { throw new InvalidDataException("A site credential is missing."); }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            using var handler = transport();
            using var http = new HttpClient(handler, disposeHandler: false);
            var api = new HomeAssistantApi(http, site);
            await using (api.ConfigureAwait(false))
            {
                return await Execute(io.Output, api, site, password, verb, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or WebSocketException or JsonException or InvalidOperationException or FormatException
            or InvalidDataException or ArgumentException or OperationCanceledException)
        {
            await io.Error.WriteLineAsync("Home Assistant did not confirm the declared owner, onboarding or core configuration.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }
    }

    private async Task<int> Execute(TextWriter output, HomeAssistantApi api, HomeAssistantSite site, string password, string verb, CancellationToken ct)
    {
        var pending = await api.Pending(ct).ConfigureAwait(false);
        var newOwner = pending?.Contains("user") == true;
        if (newOwner && verb != "apply")
        {
            await output.WriteLineAsync(("Pending onboarding: " + string.Join(", ", HomeAssistantApi.Steps.Where(pending!.Contains)) + ". Location awaits owner creation.").AsMemory(), ct).ConfigureAwait(false);
            return verb == "plan" ? 0 : 1;
        }

        var token = newOwner ? await api.CreateOwner(password, ct).ConfigureAwait(false) : await api.Login(password, ct).ConfigureAwait(false);
        var owner = confirmOwner ?? HomeAssistantOwner.Confirm;
        await owner(site, token, false, ct).ConfigureAwait(false);
        var drift = await Drift(api, site.Location, token, pending is null, ct).ConfigureAwait(false);
        if ((pending is null || pending.Count == 0) && drift.Length == 0)
        {
            await output.WriteLineAsync("No changes.".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        if (verb != "apply")
        {
            var changes = HomeAssistantApi.Steps.Where(step => pending?.Contains(step) == true).Concat(drift);
            await output.WriteLineAsync(("Pending: " + string.Join(", ", changes)).AsMemory(), ct).ConfigureAwait(false);
            return verb == "plan" ? 0 : 1;
        }

        foreach (var step in HomeAssistantApi.Steps.Skip(1).Where(step => pending?.Contains(step) == true))
        {
            await api.Complete(step, token, ct).ConfigureAwait(false);
        }
        if (drift.Length > 0)
        { await owner(site, token, true, ct).ConfigureAwait(false); }

        var readback = await api.Login(password, ct).ConfigureAwait(false);
        await owner(site, readback, false, ct).ConfigureAwait(false);
        var remaining = await api.Pending(ct).ConfigureAwait(false);
        if (remaining?.Count > 0 || (await Drift(api, site.Location, readback, remaining is null, ct).ConfigureAwait(false)).Length > 0)
        {
            throw new InvalidDataException("Independent owner readback did not confirm the change.");
        }

        await output.WriteLineAsync("Onboarding and location verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static async Task<string[]> Drift(HomeAssistantApi api, JsonObject desired, string token, bool requireComponent, CancellationToken ct)
    {
        var live = await api.Configuration(token, ct).ConfigureAwait(false);
        if (requireComponent && (live["components"] is not JsonArray components || !components.Any(node => (string?)node == "onboarding")))
        {
            throw new InvalidDataException("The onboarding view and component are unavailable.");
        }

        return [.. desired.Where(field => !JsonNode.DeepEquals(live[field.Key], field.Value)).Select(field => field.Key)];
    }
}
