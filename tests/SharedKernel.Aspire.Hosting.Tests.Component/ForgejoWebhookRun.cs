using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>An application model, not started, whose repository <c>owner/sample</c> sends webhooks to a project, and a seeder that talks to a fake Forgejo.</summary>
internal sealed class ForgejoWebhookRun : IAsyncDisposable
{
    /// <summary>The webhook secret, which must never reach a log.</summary>
    internal const string Secret = "webhook-secret";

    private readonly DistributedApplication _app;
    private readonly ForgejoSeeder _seeder;

    private ForgejoWebhookRun(DistributedApplication app, ForgejoRepositoryResource repository, FakeForgejo server)
    {
        _app = app;
        Repository = repository;
        _seeder = new ForgejoSeeder(
            app.Services.GetRequiredService<ResourceNotificationService>(),
            app.Services.GetRequiredService<ResourceLoggerService>(),
            new FakeHttpClientFactory(server));
    }

    /// <summary>Gets the repository.</summary>
    internal ForgejoRepositoryResource Repository { get; }

    /// <summary>Builds the model: the project is <c>worker.example</c> on the given port for containers.</summary>
    internal static ForgejoWebhookRun Create(FakeForgejo server, string folder, int port, params string[] paths)
    {
        var builder = DistributedApplication.CreateBuilder([]);
        var worker = builder.AddExecutable("worker", "worker", ".").WithHttpsEndpoint();
        AllocatedEndpoints.Allocate(worker.Resource, "https", 5300);
        AllocatedEndpoints.AllocateInContainerNetwork(worker.Resource, "https", "worker.example", port);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo")).WithAdministrator("owner");
        AllocatedEndpoints.Allocate(forgejo.Resource, "http", 4300);
        var secret = builder.AddParameter("hook-secret", Secret, secret: true);
        var repository = forgejo.AddRepository("sample", folder);
        foreach (var path in paths)
        {
            repository.WithWebhook(worker.GetEndpoint("https"), path, secret, "issues_only", "issue_label");
        }

        return new ForgejoWebhookRun(builder.Build(), repository.Resource, server);
    }

    /// <summary>Seeds the repository as the ready server would.</summary>
    internal async Task Seed() => await _seeder.Seed(Repository, TestContext.Current.CancellationToken);

    /// <summary>Gets the state of the repository resource.</summary>
    internal string? State() =>
        _app.Services.GetRequiredService<ResourceNotificationService>().TryGetCurrentState(Repository.Name, out var current)
            ? current.Snapshot.State?.Text
            : null;

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
