using System.CommandLine;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Inventory.Tool;

/// <summary>Provides explicit remote verification of an initialized site identity provider.</summary>
internal static class IdentityCommandLine
{
    /// <summary>Creates read-only commission verification using the site's selected HTTPS or loopback origin.</summary>
    internal static Command Create(Func<string, SecretRef, string, CancellationToken, Task<Result<SecretBytes>>>? readToken = null, Func<HttpMessageHandler>? handler = null)
    {
        var site = new System.CommandLine.Option<string>("--site") { Required = true, Description = "Path to the versioned site YAML." };
        var service = new System.CommandLine.Option<string>("--service") { Required = true, Description = "Selected Authentik service ID." };
        var identity = new System.CommandLine.Option<string>("--age-identity") { Required = true, Description = "Age identity file for the protected operator readback." };
        var verify = new Command("verify", "Verify the operator's token, discovery and the declared authorization-code clients.") { site, service, identity };
        verify.SetAction((parsed, token) => Verify(parsed, parsed.GetRequiredValue(site), parsed.GetRequiredValue(service), parsed.GetRequiredValue(identity), readToken ?? ReadToken, handler ?? OpenHandler, token));
        return new Command("identity", "Observe the declared identity provider through its published origin.") { verify };
    }

    private static async Task<int> Verify(ParseResult parsed, string site, string selected, string identityFile,
        Func<string, SecretRef, string, CancellationToken, Task<Result<SecretBytes>>> readToken, Func<HttpMessageHandler> openHandler, CancellationToken token)
    {
        var error = parsed.InvocationConfiguration.Error;
        var loaded = await InventoryYamlReader.ReadFile(site, token).ConfigureAwait(false);
        if (loaded.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(error, invalid);
        }

        if (loaded.Value.Services.OfType<AuthentikService>().SingleOrDefault(item => item.Id == selected) is not { } service)
        {
            await error.WriteLineAsync("Select a declared Authentik service.".AsMemory(), token).ConfigureAwait(false);
            return 1;
        }

        var root = Path.GetDirectoryName(Path.GetFullPath(site))!;
        var policy = await InventorySecretVerifier.Verify(loaded.Value, root, token).ConfigureAwait(false);
        if (policy.TryGetError(out var rejected))
        {
            return InventoryCommandLine.Report(error, rejected);
        }

        var tokenBinding = service.Identity.Bindings.Single(binding => binding.Variable == "AK_ADMIN_TOKEN");
        var reference = SecretRef.Create(tokenBinding.Password.Secret).Value;
        var decrypted = await readToken(root, reference, identityFile, token).ConfigureAwait(false);
        if (decrypted.TryGetError(out var unavailable))
        {
            return InventoryCommandLine.Report(error, unavailable);
        }

        using var secret = decrypted.Value;
        using var handler = openHandler();
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 512 * 1024 };
        var verified = await AuthentikReadback.Check(http, service, secret, token).ConfigureAwait(false);
        if (verified.TryGetError(out var failure))
        {
            return InventoryCommandLine.Report(error, failure);
        }

        await parsed.InvocationConfiguration.Output.WriteLineAsync("Operator identity, issuer discovery and authorization-code clients verified.".AsMemory(), token).ConfigureAwait(false);
        return 0;
    }

    private static HttpClientHandler OpenHandler() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true };

    private static Task<Result<SecretBytes>> ReadToken(string root, SecretRef reference, string identityFile, CancellationToken token)
    {
        var identity = AgeIdentityRef.Create(identityFile);
        var sops = PathExecutableResolver.Default.Find("sops");
        if (identity.IsFailure || sops is null)
        {
            return Task.FromResult(Result.Error<SecretBytes>("Supply an age identity file and the SOPS executable."));
        }

        return new ProcessSopsTool(new SystemToolRunner(), sops).DecryptValue(root, reference, identity.Value, token);
    }
}
