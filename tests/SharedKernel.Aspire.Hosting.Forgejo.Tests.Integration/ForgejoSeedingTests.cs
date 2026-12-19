#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Checks seeding against a real server: the first start, what a consumer can do with it, and a later start on the same storage.</summary>
public sealed class ForgejoSeedingTests
{
    [Fact]
    public async Task A_seeded_repository_can_be_cloned_and_survives_a_second_start_with_another_password()
    {
        // Arrange
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(8));
        var ct = timeout.Token;
        using var server = new SelfSignedServer();
        var source = Directory.CreateDirectory(Path.Combine(server.WorkingDirectory, "source", "docs")).Parent.ShouldNotBeNull();
        await File.WriteAllTextAsync(Path.Combine(source.FullName, "docs", "guide.md"), "from the folder", ct);
        await using var runtime = new ForgejoRuntime();
        var stack = new SeededForgejo(server, source.FullName, $"test-forgejo-seed-{Guid.NewGuid():N}");
        await runtime.CreateVolumes(ct, [.. stack.Volumes]);

        // Act
        string firstToken;
        string cloned;
        JsonElement[] issues;
        await using (var first = await stack.Start("first-Password-1", ct))
        {
            var connection = new DbConnectionStringBuilder { ConnectionString = await first.GetConnectionString("sample", ct) };
            firstToken = (string)connection["Token"];
            await new GitClient(server.AuthorityPath, "example-owner", firstToken)
                .Run(server.WorkingDirectory, ct, "clone", $"{connection["Endpoint"]}/{connection["Repository"]}.git", "clone");
            cloned = await File.ReadAllTextAsync(Path.Combine(server.WorkingDirectory, "clone", "docs", "guide.md"), ct);
            issues = await SeededForgejo.Issues(server, connection, ct);
        }

        await using var second = await stack.Start("second-Password-2", ct);
        var kept = new DbConnectionStringBuilder { ConnectionString = await second.GetConnectionString("sample", ct) };
        var keptIssues = await SeededForgejo.Issues(server, kept, ct);
        var webhooks = await SeededForgejo.Webhooks(server, kept, ct);
        using var api = server.CreateClient(new Uri((string)kept["Endpoint"]));
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", firstToken);
        using var replaced = await api.GetAsync(new Uri("/api/v1/user", UriKind.Relative), ct);

        // Assert
        cloned.ShouldBe("from the folder");
        issues.Select(SeededForgejo.Describe).ToArray().ShouldBe(["Outside by example-stranger []", "Ready by example-owner [agent: ready]"]);
        keptIssues.Select(SeededForgejo.Describe).ToArray().ShouldBe(issues.Select(SeededForgejo.Describe).ToArray());
        webhooks.ShouldHaveSingleItem().ShouldEndWith("/example-hook", StringComparison.Ordinal);
        replaced.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
