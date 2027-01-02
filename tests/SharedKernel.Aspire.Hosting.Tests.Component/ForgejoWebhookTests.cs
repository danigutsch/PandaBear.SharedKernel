using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests how a local Forgejo tells a resource on this machine about changes.</summary>
public sealed class ForgejoWebhookTests
{
    private const string AllowedHosts = "FORGEJO__webhook__ALLOWED_HOST_LIST";

    [Fact]
    public async Task A_webhook_uses_the_address_that_the_container_reaches()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo();
        await using var run = ForgejoWebhookRun.Create(server, folder.Path, 7001, "/webhooks/1");

        // Act
        await run.Seed();

        // Assert
        run.State().ShouldBe(KnownResourceStates.Running);
        using var request = JsonDocument.Parse(server.Bodies["POST /repos/owner/sample/hooks"]);
        var hook = request.RootElement;
        hook.GetProperty("type").GetString().ShouldBe("forgejo");
        hook.GetProperty("active").GetBoolean().ShouldBeTrue();
        hook.GetProperty("events").EnumerateArray().Select(static name => name.GetString()).ToArray().ShouldBe(["issues_only", "issue_label"]);
        hook.GetProperty("config").GetProperty("content_type").GetString().ShouldBe("json");
        server.Webhooks[1].ShouldBe(("https://worker.example:7001/webhooks/1", ForgejoWebhookRun.Secret));
    }

    [Fact]
    public async Task A_kept_repository_gets_the_address_and_secret_of_this_run_and_keeps_other_webhooks()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo { RepositoryExists = true, RepositoryIsEmpty = false };
        server.Webhooks.Add(1, ("https://worker.example:6000/webhooks/1", "old"));
        server.Webhooks.Add(2, ("https://chat.example/webhooks/other", "own"));
        await using var run = ForgejoWebhookRun.Create(server, folder.Path, 7001, "/webhooks/1");

        // Act
        await run.Seed();

        // Assert
        server.Webhooks.Values.Select(static hook => hook.Address).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe(["https://chat.example/webhooks/other", "https://worker.example:7001/webhooks/1"]);
        server.Webhooks.Values.Select(static hook => hook.Secret).ShouldContain(ForgejoWebhookRun.Secret);
    }

    [Fact]
    public async Task The_server_may_call_the_hosts_of_its_webhooks_and_no_other()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        using var server = new FakeForgejo();
        await using var run = ForgejoWebhookRun.Create(server, folder.Path, 7001, "/webhooks/1", "/webhooks/2");

        // Act
        var variables = await AppHostModel.EvaluateEnvironment(run.Repository.Forgejo, new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), TestContext.Current.CancellationToken);
        var allowed = await ((ReferenceExpression)variables[AllowedHosts]).GetValueAsync(
            new ValueProviderContext { Network = KnownNetworkIdentifiers.DefaultAspireContainerNetwork }, TestContext.Current.CancellationToken);

        // Assert
        allowed.ShouldBe("worker.example");
    }

    [Fact]
    public async Task A_publish_has_no_webhook()
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);
        var worker = builder.AddExecutable("worker", "worker", ".").WithHttpsEndpoint();
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo")).WithAdministrator("owner");

        // Act
        forgejo.AddRepository("sample", folder.Path).WithWebhook(worker.GetEndpoint("https"), "/hook", builder.AddParameter("hook-secret", secret: true), "issues_only");
        var variables = await AppHostModel.EvaluateEnvironment(forgejo.Resource, builder.ExecutionContext, TestContext.Current.CancellationToken);

        // Assert
        variables.Keys.ShouldNotContain(AllowedHosts);
    }

    [Theory]
    [InlineData("hook", "issues_only", "path")]
    [InlineData("//other.example/hook", "issues_only", "path")]
    [InlineData("/hook", null, "events")]
    public void A_path_outside_the_resource_and_a_webhook_without_events_are_refused(string path, string? subscribed, string parameter)
    {
        // Arrange
        using var folder = new TemporaryDirectory();
        var builder = DistributedApplication.CreateBuilder([]);
        var worker = builder.AddExecutable("worker", "worker", ".").WithHttpsEndpoint();
        var repository = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo")).WithAdministrator("owner").AddRepository("sample", folder.Path);
        string[] events = subscribed is null ? [] : [subscribed];

        // Act
        Action add = () => repository.WithWebhook(worker.GetEndpoint("https"), path, builder.AddParameter("hook-secret", secret: true), events);

        // Assert
        add.ShouldThrow<ArgumentException>().ParamName.ShouldBe(parameter);
    }
}
