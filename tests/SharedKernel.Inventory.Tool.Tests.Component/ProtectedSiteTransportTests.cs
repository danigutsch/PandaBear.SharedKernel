using System.CommandLine;
using System.Net;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the default transport of a protected-site verification: no redirect is followed, no cookie is kept, and the wait and the body are bounded.</summary>
public sealed class ProtectedSiteTransportTests
{
    [Fact]
    public async Task The_default_transport_follows_no_redirect_keeps_no_cookie_and_bounds_the_wait_and_the_body()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var samples = Path.Join(AppContext.BaseDirectory, "Sites");
        var site = Path.Join(root.Path, "site.yaml");
        File.Copy(Path.Join(samples, "authentik.yaml"), site);
        File.Copy(Path.Join(samples, "authentik-lab.sops.yaml"), Path.Join(root.Path, "authentik-lab.sops.yaml"));
        using var server = new RedirectingServer();
        HttpStatusCode? first = null;
        TimeSpan? wait = null;
        long? buffer = null;
        var identity = new ProtectedSiteCommand<AuthentikService>("identity", "d", "v", "done", static service => service.Identity.Bindings.Where(static binding => binding.Variable == "AK_ADMIN_TOKEN").ShouldHaveSingleItem().Password.Secret,
            async (http, _, _, ct) =>
            {
                wait = http.Timeout;
                buffer = http.MaxResponseContentBufferSize;
                using var redirect = await http.GetAsync(new Uri(server.Origin, "/start"), ct);
                first = redirect.StatusCode;
                using var after = await http.GetAsync(new Uri(server.Origin, "/after"), ct);
                return Result.Ok();
            });
        var verify = new RootCommand { identity.Create((_, _, _, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf("operator-proof"u8)))) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exit = await verify.Parse(["identity", "verify", "--site", site, "--service", "identity", "--age-identity", "private.age"])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(0, error.ToString());
        first.ShouldBe(HttpStatusCode.Found);
        server.Paths.ShouldBe(["/start", "/after"]);
        server.Cookies.ShouldBe([null, null]);
        wait.ShouldBe(TimeSpan.FromSeconds(15));
        buffer.ShouldBe(512 * 1024);
    }
}
