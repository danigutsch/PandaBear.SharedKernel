using System.Data.Common;
using System.Net.Http.Headers;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>Uses the normal command parser for capture, fencing, failed target checks, restoration and independent verification.</summary>
internal sealed class SiteRecoveryCommands(string handover)
{
    private readonly DbConnectionStringBuilder _details = new() { ConnectionString = handover };
    private readonly string _tokenVariable = "SITE_RECOVERY_READ_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
    private string Root => (string)_details["Root"];

    private string Credentials => Path.Join(Root, "credentials.yaml");

    /// <summary>Checks an ordinary backup and a fenced transfer, including refused operations and an authenticated external readback.</summary>
    public async Task Exercise(CancellationToken ct)
    {
        var archive = Path.Join(Root, "final.age");
        var ordinary = Path.Join(Root, "ordinary.age");
        var key = Path.Join(Root, "archive.agekey");
        var source = Selection("source", "");
        var target = Selection("target", "");
        var original = Selection("source", "source-");
        await File.WriteAllTextAsync(Credentials, $"version: 1\ncredentials:\n  SERVICE_RECOVERY_TOKEN:\n    env: {_tokenVariable}\n", ct);
        Environment.SetEnvironmentVariable(_tokenVariable, (string)_details["Token"]);
        try
        {
            var sourceSite = await Deployment("source", ct);
            var targetSite = await Deployment("target", ct);
            var reader = (string)_details["Token"];
            var interruptedSource = new RecoveryEngine(new LostAcknowledgement("stop", (string)_details["SourceForge"]), PathExecutableResolver.Default);
            Func<Task> attemptedBackup = async () => await interruptedSource.Backup(sourceSite, Path.Join(Root, "interrupted.age"), reader, false, ct);
            await attemptedBackup.ShouldThrow<IOException>();
            await Read("SourceUri", ct);
            await Invoke(["backup", .. source, "--archive", ordinary], 0, ct);
            await Read("SourceUri", ct);
            await Invoke(["restore", .. target, .. original, "--archive", ordinary, "--identity", key], 1, ct);
            await Invoke(["fence", .. source, "--archive", archive], 0, ct);
            await Invoke(["fence", .. source, "--archive", archive], 0, ct);
            string[] restore = ["restore", .. target, .. original, "--archive", archive, "--identity", key];
            await using var runtime = new ForgejoRuntime();
            await QueryTarget(runtime, "CREATE TABLE preservation_check (value integer); INSERT INTO preservation_check VALUES (17)", ct);
            await Invoke(restore, 1, ct);
            var retained = await QueryTarget(runtime, "SELECT value FROM preservation_check", ct);
            retained.Trim().ShouldBe("17");
            await QueryTarget(runtime, "DROP TABLE preservation_check", ct);
            var interruptedTarget = new RecoveryEngine(new LostAcknowledgement("start", (string)_details["TargetForge"]), PathExecutableResolver.Default);
            Func<Task> attemptedRestore = async () => await interruptedTarget.Restore(sourceSite, targetSite, archive, AgeIdentityRef.Create(key).Value, reader, ct);
            await attemptedRestore.ShouldThrow<IOException>();
            var restoredObjects = await QueryTarget(runtime, "SELECT count(*) FROM pg_tables WHERE schemaname='public'", ct);
            restoredObjects.Trim().ShouldBe("0");
            var stopped = await runtime.Run(ct, "inspect", "--format", "{{.State.Running}}", (string)_details["TargetForge"]);
            stopped.Trim().ShouldBe("false");
            await Invoke(restore, 0, ct);
            await Invoke(["verify", .. target, "--archive", archive, "--identity", key], 0, ct);
            await Invoke(restore, 0, ct);
            await Read("TargetUri", ct);
        }
        finally
        {
            Environment.SetEnvironmentVariable(_tokenVariable, null);
        }
    }

    private string[] Selection(string site, string prefix) =>
        ["--" + prefix + "site", Path.Join(Root, site, "site.yaml"), "--" + prefix + "host", site, "--" + prefix + "service", site + "-forge",
         "--" + prefix + "project", (string)_details[site == "source" ? "SourceProject" : "TargetProject"], "--" + prefix + "compose", Path.Join(Root, site, "deployment", "docker-compose.yaml")];

    private async Task<RecoveryDeployment> Deployment(string name, CancellationToken ct)
    {
        var selected = await InventoryYamlReader.ReadFile(Path.Join(Root, name, "site.yaml"), ct);
        return RecoveryDeployment.Select(selected.ShouldBeSuccess(), name, name + "-forge", (string)_details[name == "source" ? "SourceProject" : "TargetProject"],
            Path.Join(Root, name, "deployment", "docker-compose.yaml"));
    }

    private async Task<string> QueryTarget(ForgejoRuntime runtime, string statement, CancellationToken ct) =>
        await runtime.Run(ct, "exec", (string)_details["TargetDatabase"], "sh", "-ec",
            "export PGPASSWORD=\"$POSTGRES_PASSWORD\"; exec psql -X -qwAt -v ON_ERROR_STOP=1 -U postgres --dbname=app --command=\"$1\"", "test", statement);

    private async Task Invoke(string[] args, int expected, CancellationToken ct)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var parsed = RecoveryCommand.Create().Parse([.. args, "--credentials", Credentials]);
        var actual = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output, Error = error }, ct);
        actual.ShouldBe(expected, error.ToString());
    }

    private async Task Read(string uri, CancellationToken ct)
    {
        using var client = new HttpClient { BaseAddress = new Uri((string)_details[uri]) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", (string)_details["Token"]);
        await ForgejoRepository.WaitForApi(client, ct);
        var blob = await ForgejoRepository.ReadBlob(client, ct);
        blob.ShouldBe((string)_details["Blob"]);
    }
}
