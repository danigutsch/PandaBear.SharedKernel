using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Secrets;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks issuer binding, redirect refusal and independent operator identity proof.</summary>
public sealed class AuthentikReadbackTests
{
    private static readonly Uri Origin = new("https://identity.example.test/");
    private static readonly Uri Callback = new("https://notebook.example.test/signin");

    [Fact]
    public void Exposes_readback_of_the_selected_site_and_identity_provider()
    {
        // Arrange
        var root = InventoryCommandLine.Create();

        // Act
        var command = root.Parse(["identity", "verify", "--site", "lab.yaml", "--service", "lab-id", "--age-identity", "owner.age"]);

        // Assert
        command.Errors.ShouldBeEmpty();
        command.CommandResult.Command.Name.ShouldBe("verify");
    }

    [Theory]
    [InlineData(302, "/if/flow/login/", true)]
    [InlineData(303, "https://notebook.example.test/signin?code=ok&state=state", true)]
    [InlineData(307, "/if/flow/login/?next=authorize", true)]
    [InlineData(200, "/if/flow/login/", false)]
    [InlineData(302, null, false)]
    [InlineData(302, "//outside.example.test/if/flow/login/", false)]
    [InlineData(302, "https://user@identity.example.test/if/flow/login/", false)]
    [InlineData(302, "/if/flow/login/?error=invalid_request", false)]
    [InlineData(302, "/if/flow/login/#error=invalid_request", false)]
    [InlineData(302, "https://notebook.example.test/signin?code=ok&state=other", false)]
    [InlineData(302, "https://notebook.example.test/signin?code=ok&code=b&state=state", false)]
    [InlineData(302, "https://notebook.example.test/signin?encoded&state=state", false)]
    [InlineData(302, "https://notebook.example.test/changed?code=ok&state=state", false)]
    public void Judges_query_and_fragment_against_the_exact_registered_callback(int status, string? location, bool accepted)
    {
        // Act, Assert
        AuthentikAuthorization.Accepted(Origin, Callback, (HttpStatusCode)status, location is null ? null : new Uri(location, UriKind.RelativeOrAbsolute), "state").ShouldBe(accepted);
    }

    [Theory]
    [InlineData("accepted", true)]
    [InlineData("token", false)]
    [InlineData("protected", false)]
    [InlineData("wrong-user", false)]
    [InlineData("regular-user", false)]
    [InlineData("discovery-status", false)]
    [InlineData("malformed", false)]
    [InlineData("issuer", false)]
    [InlineData("authorization_endpoint", false)]
    [InlineData("token_endpoint", false)]
    [InlineData("jwks_uri", false)]
    [InlineData("denied-grant", false)]
    public async Task Bears_the_token_only_to_the_declared_operator_endpoint(string scenario, bool accepted)
    {
        // Arrange
        var result = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "authentik.yaml"), TestContext.Current.CancellationToken);
        var service = result.ShouldBeSuccess().Services.OfType<AuthentikService>().ShouldHaveSingleItem();
        using var token = SecretBytes.CopyOf(Encoding.UTF8.GetBytes(scenario == "token" ? "bad\nheader" : "test-token"));
        using var handler = new DelegateHttpMessageHandler(request =>
        {
            request.RequestUri!.Host.ShouldBe(Origin.Host);
            if (request.RequestUri.AbsolutePath == "/api/v3/core/users/me/")
            {
                request.Headers.Authorization.ShouldNotBeNull().Parameter.ShouldBe("test-token");
                var user = new JsonObject { ["username"] = scenario == "wrong-user" ? "someone" : "operator-example", ["is_superuser"] = scenario != "regular-user" };
                return new HttpResponseMessage(scenario == "protected" ? HttpStatusCode.Forbidden : HttpStatusCode.OK)
                {
                    Content = new StringContent(new JsonObject { ["user"] = user }.ToJsonString())
                };
            }

            request.Headers.Authorization.ShouldBeNull();
            if (request.RequestUri.AbsolutePath.EndsWith("openid-configuration", StringComparison.Ordinal))
            {
                var metadata = new JsonObject
                {
                    ["issuer"] = new Uri(Origin, "application/o/notebook/").AbsoluteUri,
                    ["authorization_endpoint"] = new Uri(Origin, "application/o/authorize/").AbsoluteUri,
                    ["token_endpoint"] = new Uri(Origin, "application/o/token/").AbsoluteUri,
                    ["jwks_uri"] = new Uri(Origin, "application/o/notebook/jwks/").AbsoluteUri
                };
                if (metadata.ContainsKey(scenario))
                {
                    metadata[scenario] = "https://outside.example.test/";
                }

                return new HttpResponseMessage(scenario == "discovery-status" ? HttpStatusCode.NotFound : HttpStatusCode.OK)
                {
                    Content = new StringContent(scenario == "malformed" ? "invalid" : metadata.ToJsonString())
                };
            }

            request.RequestUri.Query.ShouldContain("client_id=notebook-client", StringComparison.Ordinal);
            var grant = new HttpResponseMessage(HttpStatusCode.Redirect);
            grant.Headers.Location = new Uri(scenario == "denied-grant" ? "/if/flow/login/#error=invalid" : "/if/flow/login/", UriKind.Relative);
            return grant;
        });
        using var http = new HttpClient(handler);

        // Act
        var checkedIdentity = await AuthentikReadback.Check(http, service, token, TestContext.Current.CancellationToken);

        // Assert
        checkedIdentity.IsSuccess.ShouldBe(accepted);
    }
}
