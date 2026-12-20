using static SharedKernel.InfrastructureInventory.Yaml.Tests.Unit.ServiceArtifactFixture;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the binding between inventory placement and its approved native Compose artifact.</summary>
public sealed class InventoryComposeInspectorTests
{
    [Fact]
    public void Approved_placement_requires_exact_host_mounts_password_selectors_and_pinned_images()
    {
        // Act
        var result = InventoryComposeInspector.Images(Site(), "host", Compose);

        // Assert
        result.ShouldBeSuccess().Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["forge", "store"]);
    }

    [Theory]
    [InlineData("pg_isready", "echo")]
    [InlineData("http://localhost:3000/api/healthz", "http://localhost:3000/missing")]
    [InlineData("FORGEJO__security__INSTALL_LOCK: true", "EXTRA_SETTING: 1\n      FORGEJO__security__INSTALL_LOCK: true")]
    public void Requires_the_provider_readiness_command_and_declared_environment(string original, string replacement)
    {
        // Act
        var changed = Compose.Replace(original, replacement, StringComparison.Ordinal);

        // Assert
        InventoryComposeInspector.Images(Site(), "host", changed).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("/srv/test/forge/config", "/srv/other-site/forge/config")]
    [InlineData("db8::b", "db8::c")]
    [InlineData("8181:3000", "8182:3000")]
    [InlineData("DB_PASS", "OTHER_VAR")]
    [InlineData("https://git.example.test/code/", "http://localhost:3000/")]
    [InlineData("unless-stopped", "no")]
    [InlineData("POSTGRES_HOST_AUTH_METHOD: scram-sha-256", "POSTGRES_HOST_AUTH_METHOD: trust")]
    [InlineData("--auth-local=scram-sha-256", "--auth-local=trust")]
    [InlineData("INSTALL_LOCK: true", "INSTALL_LOCK: false")]
    [InlineData("DISABLE_REGISTRATION: true", "DISABLE_REGISTRATION: false")]
    [InlineData("DISABLE_SSH: true", "DISABLE_SSH: false")]
    [InlineData("DB_TYPE: postgres", "DB_TYPE: sqlite3")]
    [InlineData("condition: service_healthy", "condition: service_started")]
    [InlineData("codeberg.org/forgejo/forgejo@sha256:", "codeberg.org/forgejo/forgejo:")]
    [InlineData("source: /srv/test/database", "source: /var/run/docker.sock")]
    [InlineData("restart: unless-stopped", "privileged: true")]
    public void Refuses_inputs_belonging_to_a_different_host_or_privilege_contract(string before, string after)
    {
        // Act, Assert
        InventoryComposeInspector.Images(Site(), "host", Compose.Replace(before, after, StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("host", "invalid")]
    [InlineData("absent", Compose)]
    [InlineData("host", "services: [")]
    [InlineData("host", "services: {}\nnetworks: {aspire: {driver: bridge}}")]
    public void Declines_missing_hosts_and_invalid_native_documents(string host, string yaml)
    {
        // Act, Assert
        InventoryComposeInspector.Images(Site(), host, yaml).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Uses_the_guest_address_by_default_and_checks_the_external_ssh_clone_address()
    {
        // Arrange
        var site = Site();
        var forge = (ForgejoService)site.Services[1];
        site = site with { Services = [site.Services[0], forge with { ExternalUrl = null, Ssh = new ServiceSshEndpoint("web", "git.example.test", 2822) }] };

        // Act
        var yaml = Compose.Replace("https://git.example.test/code/", "http://[2001:db8::b]:8181/", StringComparison.Ordinal)
            .Replace("DISABLE_SSH: true", "DISABLE_SSH: false\n      FORGEJO__server__SSH_LISTEN_PORT: 2222\n      FORGEJO__server__SSH_DOMAIN: git.example.test\n      FORGEJO__server__SSH_PORT: 2822", StringComparison.Ordinal)
            .Replace("8181:3000']", "8181:3000', '[2001:db8::b]:2822:2222']", StringComparison.Ordinal);

        // Assert
        InventoryComposeInspector.Images(site, "host", yaml).ShouldBeSuccess();
        InventoryComposeInspector.Images(site, "host", yaml.Replace("SSH_PORT: 2822", "SSH_PORT: 2222", StringComparison.Ordinal)).IsFailure.ShouldBeTrue();
    }
}
