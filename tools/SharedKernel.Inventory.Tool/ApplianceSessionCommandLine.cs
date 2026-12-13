using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes a bounded persistent client for controller-owned Home Assistant and TrueNAS WebSocket sessions.</summary>
internal static class ApplianceSessionCommandLine
{
    /// <summary>Creates the two native application protocol sessions with platform TLS validation.</summary>
    internal static Command Create()
    {
        var root = new Command("websocket-session", "Open a framed local controller session to an appliance WebSocket API.");
        foreach (var protocol in new[] { "home-assistant", "truenas" })
        {
            var endpoint = new Option<string>("--endpoint") { Required = true, Description = "Appliance WebSocket endpoint including its API path." };
            var timeout = new Option<int>("--timeout") { DefaultValueFactory = _ => 30, Description = "Deadline per connection and complete request in seconds." };
            var bundle = new Option<string?>("--ca-bundle") { Description = "Trusted PEM root bundle file for TLS." };
            var command = new Command(protocol, "Connect with the platform TLS trust store and exchange framed local JSON requests.") { endpoint, timeout, bundle };
            command.SetAction(async (args, ct) =>
            {
                if (!TryEndpoint(protocol, args.GetRequiredValue(endpoint), out var uri) || args.GetRequiredValue(timeout) is < 1 or > 3600)
                {
                    await args.InvocationConfiguration.Error.WriteLineAsync("Supply an appliance API endpoint and a timeout from 1 to 3600 seconds.".AsMemory(), ct).ConfigureAwait(false);
                    return ToolExitCodes.NoResult;
                }

                using var input = Console.OpenStandardInput();
                using var output = Console.OpenStandardOutput();
                return await ApplianceSessionHost.Run(protocol, uri!, TimeSpan.FromSeconds(args.GetRequiredValue(timeout)), args.GetValue(bundle), input, output, ct).ConfigureAwait(false);
            });
            root.Subcommands.Add(command);
        }

        return root;
    }

    /// <summary>Rejects credentials in URLs and cleartext middleware sessions.</summary>
    internal static bool TryEndpoint(string protocol, string value, out Uri? uri)
        => Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Host.Length != 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && (protocol == "truenas" ? uri.Scheme == "wss" && uri.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal)
                : protocol == "home-assistant" && uri.Scheme is "ws" or "wss" && uri.AbsolutePath.EndsWith("/api/websocket", StringComparison.Ordinal));
}
