using System.Data.Common;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Age;

namespace SharedKernel.ServiceRecovery.Testing;

/// <summary>Owns the two independent native Compose projects for one production recovery test.</summary>
internal sealed class SiteRecoveryTrial : IAsyncDisposable
{
    /// <summary>Identifies the private test-process handover for a fully prepared pair of deployments.</summary>
    internal const string ConnectionVariable = "SHAREDKERNEL_TESTING_SITE_RECOVERY_CONNECTION";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("site-recovery-test-");
    private readonly List<RecoveryTestSite> _sites = [];

    /// <summary>Gets the logical container names this fixture starts before handing the deployments to a test.</summary>
    internal IEnumerable<string> Containers => _sites.SelectMany(site => site.Id == "source" ? new[] { site.Database, site.Forge } : [site.Database]);

    /// <summary>Provisions isolated source and restore sites and seeds a private Git file with an independent read token.</summary>
    internal async Task<string> Prepare(CancellationToken ct)
    {
        var key = AgeIdentityRef.Create(Path.Join(_root.FullName, "archive.agekey")).Value;
        var age = ProcessAgeTool.Find(new SystemToolRunner(), PathExecutableResolver.Default);
        var recipient = await age.GenerateIdentity(key, ct);
        if (recipient.IsFailure)
        {
            throw new InvalidOperationException("The private recovery test identity could not be generated.");
        }

        var source = await RecoveryTestSite.Publish(_root.FullName, "source", recipient.Value.Value, ct);
        _sites.Add(source);
        await source.Start(true, ct);
        var target = await RecoveryTestSite.Publish(_root.FullName, "target", recipient.Value.Value, ct);
        _sites.Add(target);
        await target.Start(false, ct);
        using var http = new HttpClient { BaseAddress = source.Endpoint };
        await ForgejoRepository.WaitForApi(http, ct);
        await source.ComposeCommand(ct, "exec", "-T", source.Forge, "forgejo", "admin", "user", "create", "--admin", "--username", "example-owner",
            "--email", "owner@example.invalid", "--random-password", "--random-password-length", "40", "--must-change-password=false");
        var writer = await Token(source, "fixture-writer", "write:user,write:repository", ct);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", writer);
        using var create = new StringContent("""{"name":"backup-check","auto_init":true,"private":true}""", Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(new Uri("/api/v1/user/repos", UriKind.Relative), create, ct);
        response.EnsureSuccessStatusCode();
        var reader = await Token(source, "fixture-readback", "read:repository", ct);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("token", reader);
        var blob = await ForgejoRepository.ReadBlob(http, ct);

        return new DbConnectionStringBuilder
        {
            ["Root"] = _root.FullName,
            ["SourceProject"] = source.Project,
            ["TargetProject"] = target.Project,
            ["SourceForge"] = await source.ComposeCommand(ct, "ps", "--all", "--quiet", source.Forge),
            ["TargetForge"] = await target.ComposeCommand(ct, "ps", "--all", "--quiet", target.Forge),
            ["TargetDatabase"] = await target.ComposeCommand(ct, "ps", "--all", "--quiet", target.Database),
            ["SourceUri"] = source.Endpoint.AbsoluteUri,
            ["TargetUri"] = target.Endpoint.AbsoluteUri,
            ["Blob"] = blob,
            ["Token"] = reader
        }.ConnectionString;
    }

    /// <summary>Releases both projects and the test controller's private credential and archives.</summary>
    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        foreach (var site in _sites.AsEnumerable().Reverse())
        {
            await site.Stop(timeout.Token);
        }

        _root.Delete(recursive: true);
    }

    private static async Task<string> Token(RecoveryTestSite site, string name, string scope, CancellationToken ct) =>
        await site.ComposeCommand(ct, "exec", "-T", site.Forge, "forgejo", "admin", "user", "generate-access-token", "--username", "example-owner", "--token-name", name, "--scopes", scope, "--raw");
}
