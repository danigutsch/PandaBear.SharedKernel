using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>
/// Sets up a repository in a ready server and reports the outcome as the state of its resource. A failure is reported, never thrown, so
/// it stops no other resource.
/// </summary>
/// <param name="notifications">The resource state service.</param>
/// <param name="loggers">The resource log service.</param>
/// <param name="clients">The factory of the HTTP client named <see cref="HttpClientName"/>.</param>
internal sealed class ForgejoSeeder(ResourceNotificationService notifications, ResourceLoggerService loggers, IHttpClientFactory clients)
{
    /// <summary>The name of the HTTP client that talks to Forgejo, whose logged header values are redacted.</summary>
    internal const string HttpClientName = "SharedKernel.Aspire.Hosting.Forgejo";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    // Repositories can share issue authors, and a restarted server is ready again while the previous setup still runs.
    private static readonly SemaphoreSlim Turn = new(1, 1);

    /// <summary>
    /// Creates the repository with its issues and files unless it has content, then issues the access token. The files come last: a
    /// repository without them is unfinished, and the next start of the server continues with it.
    /// </summary>
    /// <param name="repository">The repository.</param>
    /// <param name="ct">Cancelled when the server or the AppHost stops; nothing is reported then.</param>
    internal async Task Seed(ForgejoRepositoryResource repository, CancellationToken ct)
    {
        try
        {
            await Turn.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            await SeedInTurn(repository, ct).ConfigureAwait(false);
        }
        finally
        {
            Turn.Release();
        }
    }

    private async Task SeedInTurn(ForgejoRepositoryResource repository, CancellationToken ct)
    {
        var logger = loggers.GetLogger(repository);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            await Publish(repository, KnownResourceStates.Starting).ConfigureAwait(false);
            using var http = clients.CreateClient(HttpClientName);
            var client = await Connect(http, repository, timeout.Token).ConfigureAwait(false);
            if (await client.EnsureRepository(timeout.Token).ConfigureAwait(false))
            {
                var files = await ForgejoSourceFiles.Read(repository.SourceFolder, timeout.Token).ConfigureAwait(false);
                await client.EnsureIssues(repository.Issues, timeout.Token).ConfigureAwait(false);
                await client.Commit(files, timeout.Token).ConfigureAwait(false);
                ForgejoSeedingLog.Created(logger, repository.Owner, repository.Name, files.Count, repository.Issues.Count);
            }
            else
            {
                ForgejoSeedingLog.Kept(logger, repository.Owner, repository.Name);
            }

            foreach (var webhook in repository.Webhooks)
            {
                var address = await webhook.Endpoint.GetValueAsync(timeout.Token).ConfigureAwait(false);
                var secret = await webhook.Secret.GetValueAsync(timeout.Token).ConfigureAwait(false);
                await client.ReplaceWebhook(new Uri(new Uri(address!, UriKind.Absolute), webhook.Path), secret!, webhook.Events, timeout.Token).ConfigureAwait(false);
                ForgejoSeedingLog.WebhookReady(logger, repository.Owner, repository.Name, webhook.Endpoint.Resource.Name);
            }

            if (repository.Token.Current is not { } token || !await client.Accepts(token, timeout.Token).ConfigureAwait(false))
            {
                repository.Token.Issue(await client.IssueToken(timeout.Token).ConfigureAwait(false));
            }

            await Publish(repository, KnownResourceStates.Running).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The server or the AppHost is stopping, so there is nothing left to report on.
        }
        catch (ForgejoSeedingException exception)
        {
            ForgejoSeedingLog.Refused(logger, exception.Request, exception.Reason);
            await Fail(repository).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or AccessViolationException))
        {
            ForgejoSeedingLog.Failed(logger, exception is OperationCanceledException ? nameof(TimeoutException) : exception.GetType().Name);
            await Fail(repository).ConfigureAwait(false);
        }
    }

    private static async Task<ForgejoSeedingClient> Connect(HttpClient http, ForgejoRepositoryResource repository, CancellationToken ct)
    {
        var address = await repository.Forgejo.HttpEndpoint.GetValueAsync(ct).ConfigureAwait(false);
        var password = await repository.Forgejo.AdministratorPassword!.GetValueAsync(ct).ConfigureAwait(false);
        return new ForgejoSeedingClient(http, new Uri(address!, UriKind.Absolute), repository.Owner, password!, repository.Name);
    }

    private async Task Fail(ForgejoRepositoryResource repository)
    {
        repository.Token.Fail();
        await Publish(repository, KnownResourceStates.FailedToStart).ConfigureAwait(false);
    }

    private async Task Publish(ForgejoRepositoryResource repository, string state) =>
        await notifications.PublishUpdateAsync(repository, snapshot => snapshot with { State = state }).ConfigureAwait(false);
}
