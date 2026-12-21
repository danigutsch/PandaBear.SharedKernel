#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text.Json;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Checks that the API and Git work over HTTPS with certificate checks on.</summary>
public sealed class ForgejoHttpsTests
{
    [Fact]
    public async Task A_commit_pushed_over_https_is_served_by_the_API_from_the_advertised_address()
    {
        // Arrange
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = timeout.Token;
        using var server = new SelfSignedServer();
        await using var runtime = new ForgejoRuntime();
        var container = $"test-forgejo-https-{Guid.NewGuid():N}";
        var builder = AspireTestApplication.CreateBuilder();
        var database = builder.AddPostgres("postgres").WithImageTag("18.6-trixie")
            .WithImageSHA256("e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42").AddDatabase("git-db");
        builder.AddForgejo("git", database).WithContainerName(container).WithHttpsCertificate(server.Certificate);
        await using var application = await AspireTestApplication.Start(builder, ["git-db"], TimeSpan.FromMinutes(4), ct);
        var address = application.GetEndpoint("git", "http");
        using var api = server.CreateClient(address);
        await ForgejoRepository.WaitForApi(api, ct);

        // Act
        await runtime.Run(ct, "exec", container, "forgejo", "admin", "user", "create", "--username", "example-owner", "--random-password",
            "--email", "owner@example.invalid", "--must-change-password=false");
        var generatedToken = await runtime.Run(ct, "exec", container, "forgejo", "admin", "user", "generate-access-token", "--username", "example-owner",
            "--token-name", "git", "--scopes", "write:user,write:repository", "--raw");
        var token = generatedToken.Trim();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", token);
        using var created = await api.PostAsJsonAsync(new Uri("/api/v1/user/repos", UriKind.Relative), new { name = "sample", auto_init = true, @private = true }, ct);
        created.EnsureSuccessStatusCode();
        using var repository = JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
        var cloneUrl = repository.RootElement.GetProperty("clone_url").GetString().ShouldNotBeNull();
        var git = new GitClient(server.AuthorityPath, "example-owner", token);
        await git.Run(server.WorkingDirectory, ct, "clone", cloneUrl, "sample");
        var checkout = Path.Combine(server.WorkingDirectory, "sample");
        await File.WriteAllTextAsync(Path.Combine(checkout, "pushed.txt"), "pushed over HTTPS", ct);
        await git.Run(checkout, ct, "add", "pushed.txt");
        await git.Run(checkout, ct, "commit", "-m", "Add a file");
        await git.Run(checkout, ct, "push");
        var pushed = await api.GetStringAsync(new Uri("/api/v1/repos/example-owner/sample/raw/pushed.txt", UriKind.Relative), ct);

        // Assert
        address.Scheme.ShouldBe(Uri.UriSchemeHttps);
        cloneUrl.ShouldBe(new Uri(address, "/example-owner/sample.git").AbsoluteUri);
        pushed.ShouldBe("pushed over HTTPS");
        using var stranger = new HttpClient { BaseAddress = address };
        Func<Task> untrusted = async () => await stranger.GetAsync(new Uri("/api/healthz", UriKind.Relative), ct);
        var refused = await untrusted.ShouldThrow<HttpRequestException>();
        refused.InnerException.ShouldBeOfType<AuthenticationException>();
    }
}
