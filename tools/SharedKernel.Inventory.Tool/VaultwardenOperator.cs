using System.CommandLine;
using System.Security.Cryptography;
using SharedKernel.Cryptography;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declaration completely, then every secret, runs the cryptographic self-test before an account can be registered, and only then sends the first request.</summary>
/// <param name="openTransport">Creates the HTTP transport; the default never follows a redirect.</param>
/// <param name="readVariable">Reads a named credential from the environment or the credentials document.</param>
/// <param name="readStored">Decrypts one value of the encrypted store.</param>
/// <param name="selfTest">Runs the known-answer self-test of the cryptography.</param>
/// <param name="deadline">The time the whole reconciliation may take, or <see langword="null"/> for five minutes.</param>
internal sealed class VaultwardenOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readVariable = null,
    Func<string, SecretRef, string?, CancellationToken, Task<Result<SecretBytes>>>? readStored = null, Func<bool>? selfTest = null, TimeSpan? deadline = null)
{
    private readonly TimeSpan deadline = deadline ?? TimeSpan.FromMinutes(5);

    /// <summary>Runs one verb and returns 1 when the server does not match, and 2 when the declaration is invalid or a secret is missing or refused.</summary>
    /// <param name="io">The invocation streams.</param>
    /// <param name="verb"><c>plan</c>, <c>apply</c> or <c>verify</c>.</param>
    /// <param name="request">The paths of the declaration and of the encrypted store.</param>
    /// <param name="ct">Cancels the command.</param>
    public async Task<int> Run(InvocationConfiguration io, string verb, VaultwardenRequest request, CancellationToken ct)
    {
        VaultwardenSite site;
        try
        {
            site = await VaultwardenSiteReader.Read(request.Declaration, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("vault declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var root = request.Root ?? Path.GetDirectoryName(Path.GetFullPath(request.Declaration))!;
        var recipients = await VaultwardenStore.VerifyRecipients(request.Inventory, root, ct).ConfigureAwait(false);
        if (recipients.IsFailure)
        {
            await io.Error.WriteLineAsync("The encrypted store failed its recipient check; nothing was sent.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var read = readStored ?? VaultwardenStore.Read;
        var values = await VaultwardenValues.Resolve(site, readVariable ?? SiteCustody.Read, async (reference, token) => await read(root, reference, request.Identity, token).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (values.TryGetError(out var unavailable))
        {
            await io.Error.WriteLineAsync(unavailable.Detail.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        using var resolved = values.Value;
        return await Reconcile(io, verb, site, resolved, ct).ConfigureAwait(false);
    }

    private async Task<int> Reconcile(InvocationConfiguration io, string verb, VaultwardenSite site, VaultwardenValues values, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(deadline);
            using var handler = (openTransport ?? OperatorHttp.Handler)();
            using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(60) };
            return await new VaultwardenReconciliation(new VaultwardenApi(http, site.Origin, site.DeviceId), site, values, selfTest ?? CryptographySelfTest.Passes)
                .Execute(io.Output, verb, timeout.Token).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            await io.Error.WriteLineAsync(("The server did not confirm the declared state: " + ex.Message).AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (HttpRequestException ex)
        {
            await io.Error.WriteLineAsync($"The server did not answer as expected (status {(ex.StatusCode is { } status ? (int)status : 0)}); stopped without further changes.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (CryptographicException)
        {
            await io.Error.WriteLineAsync("A cryptographic check failed; stopped without further changes.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            await io.Error.WriteLineAsync("The server did not confirm the declared state.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
