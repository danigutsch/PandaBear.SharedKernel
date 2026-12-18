using System.Data.Common;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Aspire.Hosting.Forgejo.Testing;

/// <summary>Owns the isolated database names, containers and volumes used by one recovery exercise.</summary>
internal sealed class ForgejoRecovery : IAsyncDisposable
{
    /// <summary>Names the private handover to the independent test process.</summary>
    internal const string ConnectionVariable = "SHAREDKERNEL_TESTING_FORGEJO_RECOVERY_CONNECTION";
    private const string Image = "codeberg.org/forgejo/forgejo@sha256:5ef02fbcf22beef56b8c844952ffad58cfe177b6f98e46e6abb5df90b88dc8d3";
    private readonly ForgejoRuntime _runtime = new();

    /// <summary>Gets the named resources managed by this exercise.</summary>
    internal ForgejoTopology Topology { get; } = new();

    /// <summary>Allocates the five volumes owned by this recovery exercise.</summary>
    internal async Task Prepare(CancellationToken ct) =>
        await _runtime.CreateVolumes(ct, Topology.Backup, Topology.Source + "-data", Topology.Source + "-config", Topology.Restored + "-data", Topology.Restored + "-config");

    /// <summary>Stops the writer, fences only its database and opens a fresh Forgejo on the restored data.</summary>
    internal async Task<string> Restore(AspireTestApplication application, CancellationToken ct)
    {
        using var live = application.CreateHttpClient("original");
        await _runtime.Run(ct, "exec", Topology.Source, "forgejo", "admin", "user", "create", "--admin", "--username", "example-owner", "--random-password",
            "--random-password-length", "40", "--email", "owner@example.invalid", "--must-change-password=false");
        var writer = await IssueToken("fixture-writer", "write:user,write:repository", ct);
        live.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", writer);
        using var create = new StringContent("""{"name":"backup-check","auto_init":true,"private":true}""", Encoding.UTF8, "application/json");
        using var reply = await live.PostAsync(new Uri("/api/v1/user/repos", UriKind.Relative), create, ct);
        reply.EnsureSuccessStatusCode();
        var reader = await IssueToken("independent-reader", "read:repository", ct);
        live.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", reader);
        var commit = await ForgejoRepository.ReadBlob(live, ct);

        await _runtime.Run(ct, "restart", Topology.Source);
        await ForgejoRepository.WaitForApi(live, ct);
        var afterRestart = await ForgejoRepository.ReadBlob(live, ct);
        if (afterRestart != commit)
        {
            throw new InvalidDataException("The Git blob changed after restarting Forgejo.");
        }

        // Stop the only writer before capturing either half of the backup.
        await _runtime.Run(ct, "stop", Topology.Source);
        await _runtime.Run(ct, "exec", Topology.Pg, "sh", "-c", """export PGPASSWORD="$POSTGRES_PASSWORD"; exec "$@" """, "backup", "pg_dump", "--username=postgres", "--no-password", "--format=custom", "--file=/tmp/forgejo.dump", "forgejo_source_db");
        await _runtime.Run(ct, "run", "--rm", "--network", "none", "--user", "0", "--entrypoint", "tar",
            "-v", Topology.Source + "-data:/data:ro", "-v", Topology.Source + "-config:/config:ro", "-v", Topology.Backup + ":/backup",
            Image, "-cf", "/backup/files.tar", "-C", "/", "data", "config");

        await _runtime.Run(ct, "exec", Topology.Pg, "sh", "-c", """export PGPASSWORD="$POSTGRES_PASSWORD"; exec "$@" """, "fence", "psql",
            "--username=postgres", "--no-password", "--dbname=postgres", "-v", "ON_ERROR_STOP=1", "-c", "ALTER DATABASE forgejo_source_db ALLOW_CONNECTIONS false");
        await _runtime.Run(ct, "exec", Topology.Pg, "sh", "-c", """export PGPASSWORD="$POSTGRES_PASSWORD"; exec "$@" """, "restore", "pg_restore", "--username=postgres", "--no-password", "--single-transaction", "--exit-on-error",
            "--dbname=forgejo_restored_db", "/tmp/forgejo.dump");
        await _runtime.Run(ct, "run", "--rm", "--network", "none", "--user", "0", "--entrypoint", "tar",
            "-v", Topology.Restored + "-data:/data", "-v", Topology.Restored + "-config:/config", "-v", Topology.Backup + ":/backup:ro",
            Image, "-xf", "/backup/files.tar", "-C", "/");
        await application.StartResource("recovered", TimeSpan.FromMinutes(2), ct);
        await application.WaitForHealthy(["recovered"], TimeSpan.FromMinutes(2), ct);
        return new DbConnectionStringBuilder
        {
            ["Endpoint"] = application.GetEndpoint("recovered", "http").AbsoluteUri,
            ["Token"] = reader,
            ["Blob"] = commit,
        }.ConnectionString;
    }

    /// <summary>Reads the original Git blob independently from the recovered server.</summary>
    internal static async Task Verify(string handover, CancellationToken ct)
    {
        var connection = new DbConnectionStringBuilder { ConnectionString = handover };
        var endpoint = new Uri((string)connection["Endpoint"], UriKind.Absolute);
        if (!endpoint.IsLoopback || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("The recovery fixture must use a local HTTP or HTTPS endpoint.");
        }

        using var client = new HttpClient { BaseAddress = endpoint };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", (string)connection["Token"]);
        var actual = await ForgejoRepository.ReadBlob(client, ct);
        if (actual != (string)connection["Blob"])
        {
            throw new InvalidDataException("The recovered repository returned a different Git blob.");
        }
    }

    private async Task<string> IssueToken(string name, string scopes, CancellationToken ct)
    {
        var output = await _runtime.Run(ct, "exec", Topology.Source, "forgejo", "admin", "user", "generate-access-token", "--username", "example-owner",
            "--token-name", name, "--scopes", scopes, "--raw");
        return output.Trim();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _runtime.DisposeAsync();
}
