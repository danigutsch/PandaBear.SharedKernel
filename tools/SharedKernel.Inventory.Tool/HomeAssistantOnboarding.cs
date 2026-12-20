using System.CommandLine;
using SharedKernel.CommandLine;
using System.Net.WebSockets;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes owner and location reconciliation as commands and maps every failure to one generic message.</summary>
internal sealed class HomeAssistantOnboarding(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null,
    Func<HomeAssistantSite, string, bool, CancellationToken, Task>? confirmOwner = null)
{
    private readonly Func<HttpMessageHandler> transport = openTransport ?? OperatorHttp.Handler;

    /// <summary>Registers the normal CLI commands for owner and location reconciliation.</summary>
    public static void AddCommands(Command root, HomeAssistantOnboarding? controller = null)
    {
        var operation = controller ?? new();
        DeclaredStateCommand.Add(root, "Private versioned owner, credential reference and core location declaration.",
        [
            new("plan", "Read onboarding and compare the authenticated core configuration."),
            new("apply", "Complete pending onboarding and verify the applied location."),
            new("verify", "Read onboarding and compare the authenticated core configuration."),
        ], async (args, verb, site, ct) => await operation.Run(args.InvocationConfiguration, verb, site, ct).ConfigureAwait(false));
    }

    private async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        HomeAssistantSite site;
        try
        { site = await HomeAssistantSite.Read(path, ct).ConfigureAwait(false); }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync("Invalid Home Assistant site declaration.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        try
        {
            var password = (readSecret ?? SiteCustody.Read)(site.PasswordRef);
            if (string.IsNullOrEmpty(password))
            { throw new InvalidDataException("A site credential is missing."); }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            using var handler = transport();
            using var http = new HttpClient(handler, disposeHandler: false);
            var api = new HomeAssistantApi(http, site);
            await using (api.ConfigureAwait(false))
            {
                return await new HomeAssistantReconciliation(api, site, confirmOwner ?? HomeAssistantOwner.Confirm).Execute(io.Output, password, verb, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or WebSocketException or JsonException or InvalidOperationException or FormatException
            or InvalidDataException or ArgumentException or OperationCanceledException)
        {
            await io.Error.WriteLineAsync("Home Assistant did not confirm the declared owner, onboarding or core configuration.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
