namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Verifies that every approved standby role, file, native process and data dependency is bound by the site.</summary>
public sealed class AuthentikArtifactTests
{
    [Fact]
    public async Task Maps_all_images_and_accepts_reordered_equivalent_mounts()
    {
        var (site, native) = await AuthentikArtifactFixture.Load(TestContext.Current.CancellationToken);
        var mounts = native["services"]!["identity"]!["volumes"]!.AsArray();
        var last = mounts[^1]!.DeepClone();
        mounts.RemoveAt(mounts.Count - 1);
        mounts.Insert(0, last);

        var approved = InventoryComposeInspector.Images(site, "lab-cedar", native.ToJsonString());

        approved.ShouldBeSuccess().Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["identity", "identity-cache", "identity-db", "identity-worker"]);
    }

    [Theory]
    [InlineData("services/other", "{}")]
    [InlineData("services/identity-worker", null)]
    [InlineData("services/identity-db/image", "\"docker.io/library/postgres@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"")]
    [InlineData("services/identity-db/command/2", "\"exec postgres\"")]
    [InlineData("services/identity-db/command/4", "\"5917538123951982640\"")]
    [InlineData("services/identity-db/entrypoint", "[\"/bin/bash\"]")]
    [InlineData("services/identity-db/stop_grace_period", "\"1s\"")]
    [InlineData("services/identity-db/environment/POSTGRES_INITDB_ARGS", "\"--auth-local=trust\"")]
    [InlineData("services/identity-db/volumes/0/source", "\"/empty/database\"")]
    [InlineData("services/identity-db/healthcheck/test", "[\"CMD\",\"true\"]")]
    [InlineData("services/identity/image", "\"ghcr.io/goauthentik/server@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"")]
    [InlineData("services/identity-worker/command", "[\"server\"]")]
    [InlineData("services/identity/environment/AK_ADMIN_TOKEN", "\"plaintext\"")]
    [InlineData("services/identity-worker/environment/AK_NOTEBOOK_SECRET", "\"$OTHER\"")]
    [InlineData("services/identity/depends_on/identity-db/condition", "\"service_started\"")]
    [InlineData("services/identity-worker/depends_on/identity-cache", null)]
    [InlineData("services/identity/ports/0", "\"0.0.0.0:9215:9000\"")]
    [InlineData("services/identity-worker/ports", "[\"127.0.0.1:9999:9000\"]")]
    [InlineData("services/identity/healthcheck/retries", "0")]
    [InlineData("services/identity/volumes/2/read_only", "false")]
    [InlineData("services/identity-worker/volumes/3/read_only", "false")]
    [InlineData("services/identity/volumes/3/source", "\"./other/blueprints\"")]
    [InlineData("services/identity-worker/volumes/0/source", "\"/foreign/host/path\"")]
    [InlineData("services/identity/profiles", null)]
    [InlineData("services/identity-worker/profiles", "[\"default\"]")]
    [InlineData("services/identity-cache/profiles", null)]
    [InlineData("services/identity-cache/image", "\"docker.io/valkey/valkey:latest\"")]
    [InlineData("services/identity-cache/environment", "{\"ALLOW_EMPTY_PASSWORD\":\"yes\"}")]
    [InlineData("services/identity-cache/command/2", "\"9999\"")]
    [InlineData("services/identity-cache/networks", "[\"host\"]")]
    [InlineData("services/identity-cache/healthcheck/test", "[\"CMD\",\"true\"]")]
    [InlineData("services/identity-cache/volumes/0/source", "\"/other/redis\"")]
    [InlineData("configs", "{}")]
    public async Task Refuses_native_drift_before_any_guest_operations(string path, string? json)
    {
        ArgumentNullException.ThrowIfNull(path);
        var (site, native) = await AuthentikArtifactFixture.Load(TestContext.Current.CancellationToken);
        ComposeArtifactMutation.Change(native, path, json);

        var approved = InventoryComposeInspector.Images(site, "lab-cedar", native.ToJsonString());

        approved.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Refuses_a_missing_postgres_declaration_even_when_the_native_database_is_present()
    {
        var (site, native) = await AuthentikArtifactFixture.Load(TestContext.Current.CancellationToken);
        var missing = site with { Services = [.. site.Services.OfType<AuthentikService>()] };

        InventoryComposeInspector.Images(missing, "lab-cedar", native.ToJsonString()).IsFailure.ShouldBeTrue();
    }
}
