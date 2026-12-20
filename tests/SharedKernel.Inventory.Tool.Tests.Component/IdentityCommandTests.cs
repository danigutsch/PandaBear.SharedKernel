using System.CommandLine;
using System.Net;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the selected site, recipient policy, operator credential and independent transport through the command tree.</summary>
public sealed class IdentityCommandTests
{
    [Theory]
    [InlineData("unknown", 2)]
    [InlineData("policy", 2)]
    [InlineData("missing-site", 2)]
    [InlineData("key", 2)]
    [InlineData("refused", 2)]
    [InlineData("verified", 0)]
    public async Task Verifies_only_after_the_site_and_recipient_policy_agree(string scenario, int exit)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var site = Path.Join(root.Path, "site.yaml");
        var samples = Path.Join(AppContext.BaseDirectory, "Sites");
        if (scenario != "missing-site")
        {
            File.Copy(Path.Join(samples, "authentik.yaml"), site);
        }

        if (scenario != "policy")
        {
            File.Copy(Path.Join(samples, "authentik-lab.sops.yaml"), Path.Join(root.Path, "authentik-lab.sops.yaml"));
        }

        var command = IdentityCommandLine.Create((_, scalar, _, _) =>
        {
            scalar.KeyPath.ShouldBe("token");
            return Task.FromResult(scenario == "key" ? Result.Error<SecretBytes>("No identity.") : Result.Ok(SecretBytes.CopyOf("operator-proof"u8)));
        }, () => new DelegateHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/v3/core/users/me/")
            {
                return new HttpResponseMessage(scenario == "refused" ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"user":{"username":"operator-example","is_superuser":true}}""")
                };
            }

            if (request.RequestUri.AbsolutePath.EndsWith("openid-configuration", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"issuer":"https://identity.example.test/application/o/notebook/","authorization_endpoint":"https://identity.example.test/application/o/authorize/","token_endpoint":"https://identity.example.test/application/o/token/","jwks_uri":"https://identity.example.test/application/o/notebook/jwks/"}
                        """)
                };
            }

            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("/if/flow/lab/", UriKind.Relative);
            return response;
        }));
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var parsed = new RootCommand { command }.Parse(["identity", "verify", "--site", site, "--service", scenario == "unknown" ? "missing" : "identity", "--age-identity", "private.age"]);

        // Act
        var result = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(exit);
        var report = error.ToString() + output;
        report.ShouldNotContain("operator-proof", StringComparison.Ordinal);
    }
}
