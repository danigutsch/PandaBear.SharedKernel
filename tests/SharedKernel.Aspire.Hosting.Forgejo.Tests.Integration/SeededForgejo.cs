#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using System.Data.Common;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Starts a server with one seeded repository, <c>example-owner/sample</c>, on the same volumes each time.</summary>
/// <param name="server">The certificate that the server uses.</param>
/// <param name="source">The folder that the repository starts with.</param>
/// <param name="prefix">The start of the volume names.</param>
internal sealed class SeededForgejo(SelfSignedServer server, string source, string prefix)
{
    /// <summary>Gets the names of the volumes.</summary>
    internal IReadOnlyList<string> Volumes { get; } = [prefix + "-pg", prefix + "-data", prefix + "-config"];

    /// <summary>Starts the server and waits until the repository is set up.</summary>
    internal async Task<AspireTestApplication> Start(string administratorPassword, CancellationToken ct)
    {
        var builder = AspireTestApplication.CreateBuilder();
        builder.Services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(server.CreateHandler));
        var database = builder.AddPostgres("postgres", password: builder.AddParameter("pg-password", "Database-only-1", secret: true)).WithImageTag("18.6-trixie")
            .WithImageSHA256("e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42")
            .WithVolume(Volumes[0], "/var/lib/postgresql").AddDatabase("git-db");
        var git = builder.AddForgejo("git", database);
        git
            .WithDataVolumes(Volumes[1], Volumes[2])
            .WithHttpsCertificate(server.Certificate)
            .WithAdministrator("example-owner", builder.AddParameter("owner-password", administratorPassword, secret: true))
            .AddRepository("sample", source)
            .WithIssue(new ForgejoSeedIssue("Ready", "Add a guide.") { Labels = ["agent: ready"] })
            .WithIssue(new ForgejoSeedIssue("Outside", "Please.") { Author = "example-stranger" })
            .WithWebhook(git.GetEndpoint("http"), "/example-hook", builder.AddParameter("hook-secret", "Webhook-only-1", secret: true), "issues_only");
        return await AspireTestApplication.Start(builder, ["sample"], TimeSpan.FromMinutes(3), ct);
    }

    /// <summary>Reads the issues with the token of a connection string, newest first.</summary>
    internal static async Task<JsonElement[]> Issues(SelfSignedServer server, DbConnectionStringBuilder connection, CancellationToken ct)
    {
        using var api = server.CreateClient(new Uri((string)connection["Endpoint"]));
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", (string)connection["Token"]);
        using var issues = JsonDocument.Parse(await api.GetStringAsync(new Uri($"/api/v1/repos/{connection["Repository"]}/issues?sort=newest", UriKind.Relative), ct));
        return [.. issues.RootElement.EnumerateArray().Select(static issue => issue.Clone())];
    }

    /// <summary>Reads the addresses of the webhooks with the token of a connection string.</summary>
    internal static async Task<string[]> Webhooks(SelfSignedServer server, DbConnectionStringBuilder connection, CancellationToken ct)
    {
        using var api = server.CreateClient(new Uri((string)connection["Endpoint"]));
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", (string)connection["Token"]);
        using var hooks = JsonDocument.Parse(await api.GetStringAsync(new Uri($"/api/v1/repos/{connection["Repository"]}/hooks", UriKind.Relative), ct));
        return [.. hooks.RootElement.EnumerateArray().Select(static hook => hook.GetProperty("config").GetProperty("url").GetString()!)];
    }

    /// <summary>Describes an issue by its title, author and labels.</summary>
    internal static string Describe(JsonElement issue) =>
        $"{issue.GetProperty("title").GetString()} by {issue.GetProperty("user").GetProperty("login").GetString()} "
            + $"[{string.Join(", ", issue.GetProperty("labels").EnumerateArray().Select(static label => label.GetProperty("name").GetString()))}]";
}
