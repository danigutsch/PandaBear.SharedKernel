using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Inventory.Tool;

/// <summary>Verifies a selected service through its declared origin after independently checking recipient policy.</summary>
/// <param name="Name">Name of the operator command group.</param>
/// <param name="Description">Help for the command group.</param>
/// <param name="Verification">Help for the verification command.</param>
/// <param name="Success">Receipt shown after successful observation.</param>
/// <param name="Selector">Selects the independent read credential from the typed service.</param>
/// <param name="Check">Observes the expected service state through its protected native API.</param>
internal sealed record ProtectedSiteCommand<T>(string Name, string Description, string Verification, string Success, Func<T, string> Selector,
    Func<HttpClient, T, SecretBytes, CancellationToken, Task<Result>> Check) where T : InventoryService
{
    /// <summary>Creates read-only commission verification using the site's selected HTTPS or loopback origin.</summary>
    internal Command Create(Func<string, SecretRef, string, CancellationToken, Task<Result<SecretBytes>>>? readToken = null, Func<HttpMessageHandler>? handler = null)
    {
        var site = new System.CommandLine.Option<string>("--site") { Required = true, Description = "Path to the versioned site YAML." };
        var service = new System.CommandLine.Option<string>("--service") { Required = true, Description = "Selected service ID." };
        var identity = new System.CommandLine.Option<string>("--age-identity") { Required = true, Description = "Age identity file for the protected operator readback." };
        var verify = new Command("verify", Verification) { site, service, identity };
        verify.SetAction((parsed, token) => Verify(parsed, parsed.GetRequiredValue(site), parsed.GetRequiredValue(service), parsed.GetRequiredValue(identity), readToken ?? ReadToken, handler ?? OpenHandler, token));
        return new Command(Name, Description) { verify };
    }

    private async Task<int> Verify(ParseResult parsed, string site, string selected, string identityFile,
        Func<string, SecretRef, string, CancellationToken, Task<Result<SecretBytes>>> readToken, Func<HttpMessageHandler> openHandler, CancellationToken token)
    {
        var error = parsed.InvocationConfiguration.Error;
        var loaded = await InventoryYamlReader.ReadFile(site, token).ConfigureAwait(false);
        if (loaded.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(error, invalid);
        }

        if (loaded.Value.Services.OfType<T>().SingleOrDefault(item => item.Id == selected) is not { } service)
        {
            await error.WriteLineAsync("Select a declared service of this type.".AsMemory(), token).ConfigureAwait(false);
            return 1;
        }

        var root = Path.GetDirectoryName(Path.GetFullPath(site))!;
        var policy = await InventorySecretVerifier.Verify(loaded.Value, root, token).ConfigureAwait(false);
        if (policy.TryGetError(out var rejected))
        {
            return InventoryCommandLine.Report(error, rejected);
        }

        var reference = SecretRef.Create(Selector(service)).Value;
        var decrypted = await readToken(root, reference, identityFile, token).ConfigureAwait(false);
        if (decrypted.TryGetError(out var unavailable))
        {
            return InventoryCommandLine.Report(error, unavailable);
        }

        using var secret = decrypted.Value;
        using var handler = openHandler();
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 512 * 1024 };
        var verified = await Check(http, service, secret, token).ConfigureAwait(false);
        if (verified.TryGetError(out var failure))
        {
            // A refusal is not a failure of the service: the account does not fit the command, and nothing was read.
            var code = InventoryCommandLine.Report(error, failure);
            return failure.Code == ResultErrorCodes.Forbidden ? 2 : code;
        }

        await parsed.InvocationConfiguration.Output.WriteLineAsync(Success.AsMemory(), token).ConfigureAwait(false);
        return 0;
    }

    private static HttpClientHandler OpenHandler() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true };

    private static async Task<Result<SecretBytes>> ReadToken(string root, SecretRef reference, string identityFile, CancellationToken token)
    {
        var identity = AgeIdentityRef.Create(identityFile);
        var sops = PathExecutableResolver.Default.Find("sops");
        if (identity.IsFailure || sops is null)
        {
            return Result.Error<SecretBytes>("Supply an age identity file and the SOPS executable.");
        }

        return await new ProcessSopsTool(new SystemToolRunner(), sops).DecryptValue(root, reference, identity.Value, token).ConfigureAwait(false);
    }
}
