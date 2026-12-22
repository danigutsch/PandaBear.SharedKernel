using System.Data.Common;
using System.Net.Http.Headers;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>
/// Owns the credentials file and token variable of two provisioned sites and offers the operations a recovery test performs on
/// them: command invocations through the normal command parser, engines whose acknowledgement is lost once, direct queries
/// and authenticated readbacks. It checks nothing; the test states each expectation on the result it gets back.
/// </summary>
internal sealed class SiteRecoveryCommands : IDisposable
{
    private readonly DbConnectionStringBuilder _details;
    private readonly string _tokenVariable = "SITE_RECOVERY_READ_" + Guid.NewGuid().ToString("N").ToUpperInvariant();

    /// <summary>Creates the scenario from the handover that describes the two provisioned sites and writes the credentials the commands read.</summary>
    /// <param name="handover">The connection-string style description of the sites.</param>
    public SiteRecoveryCommands(string handover)
    {
        _details = new DbConnectionStringBuilder { ConnectionString = handover };
        File.WriteAllText(Credentials, $"version: 1\ncredentials:\n  SERVICE_RECOVERY_TOKEN:\n    env: {_tokenVariable}\n");
        Environment.SetEnvironmentVariable(_tokenVariable, Token);
    }

    /// <summary>Gets the read token of both sites.</summary>
    public string Token => (string)_details["Token"];

    /// <summary>Gets the selection of the source site.</summary>
    public string[] Source => Selection("source", "");

    /// <summary>Gets the selection of the target site.</summary>
    public string[] Target => Selection("target", "");

    /// <summary>Gets the selection of the source site as the site that the archive was taken from.</summary>
    public string[] OriginalSource => Selection("source", "source-");

    /// <summary>Gets the archive that an ordinary backup of the source writes.</summary>
    public string OrdinaryArchive => Path.Join(Root, "ordinary.age");

    /// <summary>Gets the archive that a fenced transfer of the source writes.</summary>
    public string FencedArchive => Path.Join(Root, "final.age");

    /// <summary>Gets the path of the identity file that opens the archives.</summary>
    public string IdentityFile => Path.Join(Root, "archive.agekey");

    /// <summary>Gets the path where a backup that loses its acknowledgement would write.</summary>
    public string InterruptedArchive => Path.Join(Root, "interrupted.age");

    /// <summary>Gets the identity reference that opens the archives.</summary>
    public AgeIdentityRef Identity => AgeIdentityRef.Create(IdentityFile).Value;

    private string Root => (string)_details["Root"];

    private string Credentials => Path.Join(Root, "credentials.yaml");

    /// <summary>Creates an engine that stops the source service but loses the acknowledgement once.</summary>
    /// <returns>The engine.</returns>
    public RecoveryEngine SourceThatLosesItsStopAcknowledgement() =>
        new(new LostAcknowledgement("stop", (string)_details["SourceForge"]), PathExecutableResolver.Default);

    /// <summary>Creates an engine that starts the target service but loses the acknowledgement once.</summary>
    /// <returns>The engine.</returns>
    public RecoveryEngine TargetThatLosesItsStartAcknowledgement() =>
        new(new LostAcknowledgement("start", (string)_details["TargetForge"]), PathExecutableResolver.Default);

    /// <summary>Reads the inventory of the source site.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The source deployment.</returns>
    public async Task<RecoveryDeployment> SourceDeployment(CancellationToken ct) => await Deployment("source", ct);

    /// <summary>Reads the inventory of the target site.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The target deployment.</returns>
    public async Task<RecoveryDeployment> TargetDeployment(CancellationToken ct) => await Deployment("target", ct);

    /// <summary>Runs the recovery command with the site credentials appended.</summary>
    /// <param name="args">The command line without the credentials option.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The exit code and error text of the run.</returns>
    public async Task<RecoveryRun> Invoke(string[] args, CancellationToken ct)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var parsed = RecoveryCommand.Create().Parse([.. args, "--credentials", Credentials]);
        var actual = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output, Error = error }, ct);
        return new RecoveryRun(actual, error.ToString());
    }

    /// <summary>Runs a statement against the target site's database.</summary>
    /// <param name="runtime">The container runtime.</param>
    /// <param name="statement">The SQL statement.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>What the statement printed.</returns>
    public async Task<string> QueryTarget(ForgejoRuntime runtime, string statement, CancellationToken ct) =>
        await runtime.Run(ct, "exec", (string)_details["TargetDatabase"], "sh", "-ec",
            "export PGPASSWORD=\"$POSTGRES_PASSWORD\"; exec psql -X -qwAt -v ON_ERROR_STOP=1 -U postgres --dbname=app --command=\"$1\"", "test", statement);

    /// <summary>Asks the container runtime whether the target service is running.</summary>
    /// <param name="runtime">The container runtime.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The runtime's text answer, <c>true</c> or <c>false</c>.</returns>
    public async Task<string> TargetServiceRunning(ForgejoRuntime runtime, CancellationToken ct) =>
        await runtime.Run(ct, "inspect", "--format", "{{.State.Running}}", (string)_details["TargetForge"]);

    /// <summary>Reads the seeded blob from the source site with the site token.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The blob that was read and the blob that was seeded.</returns>
    public async Task<RepositoryReadback> ReadSource(CancellationToken ct) => await Read("SourceUri", ct);

    /// <summary>Reads the seeded blob from the target site with the site token.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The blob that was read and the blob that was seeded.</returns>
    public async Task<RepositoryReadback> ReadTarget(CancellationToken ct) => await Read("TargetUri", ct);

    /// <inheritdoc />
    public void Dispose() => Environment.SetEnvironmentVariable(_tokenVariable, null);

    private string[] Selection(string site, string prefix) =>
        ["--" + prefix + "site", Path.Join(Root, site, "site.yaml"), "--" + prefix + "host", site, "--" + prefix + "service", site + "-forge",
         "--" + prefix + "project", (string)_details[site == "source" ? "SourceProject" : "TargetProject"], "--" + prefix + "compose", Path.Join(Root, site, "deployment", "docker-compose.yaml")];

    private async Task<RecoveryDeployment> Deployment(string name, CancellationToken ct)
    {
        var selected = await InventoryYamlReader.ReadFile(Path.Join(Root, name, "site.yaml"), ct);
        return RecoveryDeployment.Select(selected.ShouldBeSuccess(), name, name + "-forge", (string)_details[name == "source" ? "SourceProject" : "TargetProject"],
            Path.Join(Root, name, "deployment", "docker-compose.yaml"));
    }

    private async Task<RepositoryReadback> Read(string uri, CancellationToken ct)
    {
        using var client = new HttpClient { BaseAddress = new Uri((string)_details[uri]) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", Token);
        await ForgejoRepository.WaitForApi(client, ct);
        var blob = await ForgejoRepository.ReadBlob(client, ct);
        return new RepositoryReadback(blob, (string)_details["Blob"]);
    }
}
