namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Requires the exact native storage guard, three pinned roles and separate credentials of each document archive.</summary>
public sealed class PaperlessArtifactTests
{
    [Fact]
    public async Task Maps_the_three_pinned_roles_with_reordered_mounts_and_no_OIDC_registration()
    {
        // Arrange
        var (site, native) = await PaperlessArtifactFixture.Load(TestContext.Current.CancellationToken);
        var archive = site.Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        var updated = archive with { Settings = archive.Settings with { OidcProviders = null, OcrLanguages = ["eng", "por"] } };
        var web = native["services"]!["archive"]!;

        // Act
        var environment = web["environment"]!.AsObject();

        // Assert
        environment.Remove("PAPERLESS_APPS").ShouldBeTrue();
        environment.Remove("PAPERLESS_SOCIALACCOUNT_PROVIDERS").ShouldBeTrue();
        environment["PAPERLESS_OCR_LANGUAGE"] = "eng+por";
        environment["PAPERLESS_OCR_LANGUAGES"] = "por";
        var mounts = web["volumes"]!.AsArray();
        var marker = mounts[^1]!.DeepClone();
        mounts.RemoveAt(mounts.Count - 1);
        mounts.Insert(0, marker);

        var approved = InventoryComposeInspector.Images(site with { Services = [updated] }, updated.Host, native.ToJsonString());

        approved.ShouldBeSuccess().Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["archive", "archive-broker", "archive-db"]);
    }

    [Theory]
    [InlineData("services/other", "{}")]
    [InlineData("services/archive-broker", null)]
    [InlineData("services/archive-db/image", "\"postgres:17\"")]
    [InlineData("services/archive-broker/image", "\"redis:latest\"")]
    [InlineData("services/archive/image", "\"paperless:latest\"")]
    [InlineData("services/archive-db/environment/POSTGRES_INITDB_ARGS", "\"--auth-local=trust\"")]
    [InlineData("services/archive-db/environment/POSTGRES_USER", "\"${ARCHIVE_DB_USER}\"")]
    [InlineData("services/archive-db/environment/POSTGRES_PASSWORD", "\"${DOCS_PASSWORD}\"")]
    [InlineData("services/archive-db/ports", "[\"5432:5432\"]")]
    [InlineData("services/archive-db/volumes/0/source", "\"/empty/database\"")]
    [InlineData("services/archive-broker/volumes/0/target", "\"/other\"")]
    [InlineData("services/archive-broker/healthcheck/test", "[\"CMD\",\"true\"]")]
    [InlineData("services/archive-broker/network_mode", "\"host\"")]
    [InlineData("services/archive/command/2", "\"exec /init\"")]
    [InlineData("services/archive/command/4", "\"another-marker\"")]
    [InlineData("services/archive/entrypoint", "[\"/bin/bash\"]")]
    [InlineData("services/archive/environment/PAPERLESS_SECRET_KEY", "\"literal\"")]
    [InlineData("services/archive/environment/PAPERLESS_DBPASS", "\"${DOCS_PASSWORD}\"")]
    [InlineData("services/archive/environment/PAPERLESS_DBUSER", "\"${ARCHIVE_DB_USER}\"")]
    [InlineData("services/archive/environment/PAPERLESS_CONSUMER_STABILITY_DELAY", "\"0\"")]
    [InlineData("services/archive/environment/PAPERLESS_SOCIALACCOUNT_PROVIDERS", null)]
    [InlineData("services/archive/environment/PAPERLESS_OCR_LANGUAGES", "\"por\"")]
    [InlineData("services/archive/depends_on/archive-db/condition", "\"service_started\"")]
    [InlineData("services/archive/depends_on/archive-broker", null)]
    [InlineData("services/archive/ports/0", "\"0.0.0.0:9420:8000\"")]
    [InlineData("services/archive/volumes/0/source", "\"/other/index\"")]
    [InlineData("services/archive/volumes/1/target", "\"/usr/src/paperless/export\"")]
    [InlineData("services/archive/volumes/2/read_only", "true")]
    [InlineData("services/archive/volumes/3/type", "\"volume\"")]
    [InlineData("services/archive/volumes/4/source", "\"/mnt/grove-library/filing\"")]
    [InlineData("services/archive/volumes/4/read_only", "false")]
    [InlineData("services/archive/volumes/4/bind", "{\"create_host_path\":true}")]
    [InlineData("services/archive/healthcheck/retries", "1")]
    [InlineData("services/archive/stop_grace_period", "\"1s\"")]
    [InlineData("services/archive/privileged", "true")]
    public async Task Refuses_changed_native_policy(string path, string? json)
    {
        // Arrange
        var (site, native) = await PaperlessArtifactFixture.Load(TestContext.Current.CancellationToken);
        ArgumentNullException.ThrowIfNull(path);
        ComposeArtifactMutation.Change(native, path, json);

        // Act
        var approved = InventoryComposeInspector.Images(site, "lab-grove", native.ToJsonString());

        // Assert
        approved.IsFailure.ShouldBeTrue();
    }
}
