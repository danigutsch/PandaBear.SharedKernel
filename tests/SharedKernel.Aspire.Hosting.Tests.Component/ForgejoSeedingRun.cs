using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>An application model, not started, with one seeded repository, <c>owner/sample</c>, and a seeder that talks to a fake Forgejo.</summary>
internal sealed class ForgejoSeedingRun : IAsyncDisposable
{
    /// <summary>The administrator's password, which must never reach a log.</summary>
    internal const string Password = "password-secret";

    private readonly DistributedApplication _app;
    private readonly ForgejoSeeder _seeder;

    private ForgejoSeedingRun(DistributedApplication app, ForgejoRepositoryResource repository, FakeForgejo server)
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

    /// <summary>Builds the model.</summary>
    /// <param name="server">The fake server.</param>
    /// <param name="folder">The folder that the repository starts with.</param>
    /// <param name="issues">The issues that the repository starts with.</param>
    internal static ForgejoSeedingRun Create(FakeForgejo server, string folder, params ForgejoSeedIssue[] issues)
    {
        var builder = DistributedApplication.CreateBuilder([]);
        var forgejo = builder.AddForgejo("git", builder.AddPostgres("pg").AddDatabase("repo"))
            .WithAdministrator("owner", builder.AddParameter("owner-password", Password, secret: true));
        AllocatedEndpoints.Allocate(forgejo.Resource, "http", 4300);
        var repository = forgejo.AddRepository("sample", folder);
        foreach (var issue in issues)
        {
            repository.WithIssue(issue);
        }

        return new ForgejoSeedingRun(builder.Build(), repository.Resource, server);
    }

    /// <summary>Seeds the repository as the ready server would.</summary>
    internal async Task Seed() => await _seeder.Seed(Repository, TestContext.Current.CancellationToken);

    /// <summary>Gets the state of the repository resource.</summary>
    internal string? State() =>
        _app.Services.GetRequiredService<ResourceNotificationService>().TryGetCurrentState(Repository.Name, out var current)
            ? current.Snapshot.State?.Text
            : null;

    /// <summary>Gets the log of the repository resource so far.</summary>
    internal async Task<string> Log()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await foreach (var backlog in _app.Services.GetRequiredService<ResourceLoggerService>().WatchAsync(Repository).WithCancellation(timeout.Token))
        {
            return string.Join('\n', backlog.Select(line => line.Content));
        }

        return string.Empty;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
