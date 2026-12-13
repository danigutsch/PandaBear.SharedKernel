using System.CommandLine;
using System.Net.WebSockets;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one site declaration, opens one transport and maps every failure of a reconciliation to one generic message.</summary>
internal sealed class HomeAssistantAppliance(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null, HomeAssistantPolling? polling = null)
{
    private readonly Func<HttpMessageHandler> transport = openTransport ?? OperatorHttp.Handler;

    /// <summary>Validates the whole declaration before any credential is read or request is sent, then runs the reconciliation.</summary>
    internal async Task<int> Run(InvocationConfiguration io, string path, Func<HomeAssistantSite, bool> declares, string failure,
        Func<HomeAssistantContext, CancellationToken, Task<int>> work, CancellationToken ct, TimeSpan? limit = null)
    {
        var site = await Read(io, path, declares, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(limit ?? TimeSpan.FromSeconds(90));
            using var handler = transport();
            using var http = new HttpClient(handler, disposeHandler: false);
            var api = new HomeAssistantApi(http, site);
            await using (api.ConfigureAwait(false))
            {
                return await work(new(site, api, http, io.Output, readSecret ?? SiteCustody.Read, polling ?? HomeAssistantPolling.Default), timeout.Token).ConfigureAwait(false);
            }
        }
        catch (HomeAssistantRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or WebSocketException or JsonException or InvalidOperationException or FormatException
            or InvalidDataException or ArgumentException or OperationCanceledException)
        {
            await io.Error.WriteLineAsync(failure.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ex is ReadbackMismatchException ? ToolExitCodes.Failed : ToolExitCodes.NoResult;
        }
    }

    private static async Task<HomeAssistantSite?> Read(InvocationConfiguration io, string path, Func<HomeAssistantSite, bool> declares, CancellationToken ct)
    {
        try
        {
            var site = await HomeAssistantSite.Read(path, ct).ConfigureAwait(false);
            return declares(site) ? site : throw new FormatException("The command's declaration section is absent.");
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync("Invalid Home Assistant site declaration.".AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
