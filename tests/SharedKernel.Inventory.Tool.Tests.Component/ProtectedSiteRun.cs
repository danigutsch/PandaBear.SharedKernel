using System.CommandLine;
using System.Net;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>identity verify</c> against a copied sample site with scripted credential and transport.</summary>
internal sealed class ProtectedSiteRun : IDisposable
{
    private readonly TemporaryDirectory root = new();
    private readonly string service;
    private readonly Result<SecretBytes> credential;
    private readonly bool refuse;

    /// <summary>Copies the sample site and its encrypted policy file as requested.</summary>
    internal ProtectedSiteRun(string service, bool copySite = true, bool copyPolicy = true, Result<SecretBytes>? credential = null, bool refuse = false)
    {
        this.service = service;
        this.credential = credential ?? Result.Ok(SecretBytes.CopyOf("operator-proof"u8));
        this.refuse = refuse;
        var samples = Path.Join(AppContext.BaseDirectory, "Sites");
        if (copySite)
        {
            File.Copy(Path.Join(samples, "authentik.yaml"), Site);
        }

        if (copyPolicy)
        {
            File.Copy(Path.Join(samples, "authentik-lab.sops.yaml"), Path.Join(root.Path, "authentik-lab.sops.yaml"));
        }
    }

    /// <summary>Gets how many times the credential was read.</summary>
    internal int Reads { get; private set; }

    /// <summary>Gets how many requests reached the transport.</summary>
    internal int Requests { get; private set; }

    private string Site => Path.Join(root.Path, "site.yaml");

    /// <summary>Runs the command, omitting one option or asking for help.</summary>
    internal async Task<(int Exit, string Output, string Error)> Invoke(string? omit = null, bool help = false)
    {
        var command = IdentityCommandLine.Create((_, _, _, _) =>
        {
            Reads++;
            return Task.FromResult(credential);
        }, () => new DelegateHttpMessageHandler(request =>
        {
            Requests++;
            if (request.RequestUri!.AbsolutePath == "/api/v3/core/users/me/")
            {
                return new HttpResponseMessage(refuse ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"user":{"username":"operator-example","is_superuser":true}}""")
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("openid-configuration", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(Discovery)
                };
            }

            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("/if/flow/lab/", UriKind.Relative);
            return response;
        }));
        var arguments = new List<string> { "identity", "verify" };
        if (help)
        {
            arguments.Add("--help");
        }
        else
        {
            foreach (var (name, value) in new[] { ("--site", Site), ("--service", service), ("--age-identity", "private.age") })
            {
                if (name != omit)
                {
                    arguments.AddRange([name, value]);
                }
            }
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await new RootCommand { command }.Parse(arguments).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    /// <summary>Removes the copied site.</summary>
    public void Dispose() => root.Dispose();

    private const string Discovery = """{"issuer":"https://identity.example.test/application/o/notebook/","authorization_endpoint":"https://identity.example.test/application/o/authorize/","token_endpoint":"https://identity.example.test/application/o/token/","jwks_uri":"https://identity.example.test/application/o/notebook/jwks/"}""";
}
