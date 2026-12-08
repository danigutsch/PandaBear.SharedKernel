using System.Net.Http.Headers;
using System.Text;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests;

/// <summary>Recovers an initialized Git repository and its database metadata into a second Forgejo service.</summary>
public sealed class ForgejoRecoveryTests
{
    private const string Image = "codeberg.org/forgejo/forgejo@sha256:5ef02fbcf22beef56b8c844952ffad58cfe177b6f98e46e6abb5df90b88dc8d3";

    [Fact]
    public async Task Repository_content_survives_restart_and_a_restore_into_an_independent_service()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(8));
        var ct = timeout.Token;
        await using var runtime = new ForgejoRuntime();
        var prefix = $"test-forgejo-{Guid.NewGuid():N}";
        var source = prefix + "-source";
        var restored = prefix + "-restored";
        var pg = prefix + "-pg";
        var backup = prefix + "-backup";
        await runtime.CreateVolumes(ct, backup, source + "-data", source + "-config", restored + "-data", restored + "-config");
        var builder = AspireTestApplication.CreateBuilder();
        var server = builder.AddPostgres("postgres").WithContainerName(pg)
            .WithImageTag("18.6-trixie").WithImageSHA256("e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42");
        var liveDb = server.AddDatabase("source-db", "source_db");
        var recoveryDb = server.AddDatabase("restored-db", "restored_db");
        builder.AddForgejo("original", liveDb).WithContainerName(source).WithDataVolumes(source + "-data", source + "-config");
        builder.AddForgejo("recovered", recoveryDb).WithContainerName(restored).WithDataVolumes(restored + "-data", restored + "-config").WithExplicitStart();

        await using var application = await AspireTestApplication.Start(builder, ["original", "restored-db"], TimeSpan.FromMinutes(4), ct);
        using var live = application.CreateHttpClient("original");
        var password = Guid.NewGuid().ToString("N");
        await runtime.Run(ct, "exec", source, "forgejo", "admin", "user", "create", "--username", "example-owner", "--password", password,
            "--email", "owner@example.invalid", "--must-change-password=false");
        live.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"example-owner:{password}")));
        using var create = new StringContent("""{"name":"backup-check","auto_init":true,"private":true}""", Encoding.UTF8, "application/json");
        using var reply = await live.PostAsync(new Uri("/api/v1/user/repos", UriKind.Relative), create, ct);
        reply.EnsureSuccessStatusCode();
        var commit = await ForgejoRepository.ReadBlob(live, ct);

        await runtime.Run(ct, "restart", source);
        await ForgejoRepository.WaitForApi(live, ct);
        var afterRestart = await ForgejoRepository.ReadBlob(live, ct);
        afterRestart.ShouldBe(commit);

        // Stop the only writer before capturing either half of the backup.
        await runtime.Run(ct, "stop", source);
        await runtime.Run(ct, "exec", pg, "sh", "-c", """export PGPASSWORD="$POSTGRES_PASSWORD"; exec "$@" """, "backup", "pg_dump", "--username=postgres", "--no-password", "--format=custom", "--file=/tmp/forgejo.dump", "source_db");
        await runtime.Run(ct, "run", "--rm", "--network", "none", "--user", "0", "--entrypoint", "tar",
            "-v", source + "-data:/data:ro", "-v", source + "-config:/config:ro", "-v", backup + ":/backup",
            Image, "-cf", "/backup/files.tar", "-C", "/", "data", "config");

        await runtime.Run(ct, "exec", pg, "sh", "-c", """export PGPASSWORD="$POSTGRES_PASSWORD"; exec "$@" """, "fence", "psql",
            "--username=postgres", "--no-password", "--dbname=postgres", "-v", "ON_ERROR_STOP=1", "-c", "ALTER DATABASE source_db ALLOW_CONNECTIONS false");
        await runtime.Run(ct, "exec", pg, "sh", "-c", """export PGPASSWORD="$POSTGRES_PASSWORD"; exec "$@" """, "restore", "pg_restore", "--username=postgres", "--no-password", "--single-transaction", "--exit-on-error",
            "--dbname=restored_db", "/tmp/forgejo.dump");
        await runtime.Run(ct, "run", "--rm", "--network", "none", "--user", "0", "--entrypoint", "tar",
            "-v", restored + "-data:/data", "-v", restored + "-config:/config", "-v", backup + ":/backup:ro",
            Image, "-xf", "/backup/files.tar", "-C", "/");
        await application.StartResource("recovered", TimeSpan.FromMinutes(2), ct);
        await application.WaitForHealthy(["recovered"], TimeSpan.FromMinutes(2), ct);
        using var recovery = application.CreateHttpClient("recovered");
        recovery.DefaultRequestHeaders.Authorization = live.DefaultRequestHeaders.Authorization;
        var afterRecovery = await ForgejoRepository.ReadBlob(recovery, ct);
        afterRecovery.ShouldBe(commit);
    }

}
