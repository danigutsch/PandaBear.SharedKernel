using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which <c>guestVm</c> sections are accepted and what the files that they name must be.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
public sealed class GuestVmDeclarationTests
{
    private const string Refusal =
        ".config/sharedkernel-workstation.json: $.ufw.rules[1].from is in the network of the bridge of guestVm, which only that section opens.";

    [Fact]
    public async Task The_synthetic_section_is_valid()
    {
        // Arrange
        using var root = ConfiguredRoot.Create(GuestSettings.Configuration(GuestSettings.With(string.Empty, null)));

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldBeNull();
    }

    [Theory]
    [InlineData("provider", "\"other\"", "guestVm.provider must be incus")]
    [InlineData("name", "\"--sandbox\"", "guestVm.name must be")]
    [InlineData("name", "\"sand box\"", "guestVm.name must be")]
    [InlineData("cpus", "0", "guestVm.cpus must be")]
    [InlineData("memory", "\"8GB\"", "guestVm.memory must be")]
    [InlineData("incus", null, "guestVm.incus is missing")]
    [InlineData("storage.rootSize", "\"40\"", "guestVm.storage.rootSize must be")]
    [InlineData("storage.persistentMount", "\"/persist/../etc\"", "guestVm.storage.persistentMount must be")]
    [InlineData("storage.volume", null, "guestVm.storage.volume and source")]
    [InlineData("storage.source", "\"/dev/vg0/ready\"", "guestVm.storage.volume and source")]
    [InlineData("storage.volume.volumeGroup", "\"vg0/x\"", "guestVm.storage.volume.volumeGroup must be")]
    [InlineData("storage.volume.logicalVolume", "\"-n\"", "guestVm.storage.volume.logicalVolume must be")]
    [InlineData("storage.volume.size", "\"100%FREE\"", "guestVm.storage.volume.size must be")]
    [InlineData("storage.volume.mapper", "\"a b\"", "guestVm.storage.volume.mapper must be")]
    [InlineData("storage.volume.keyFile", "\"/home/example/key\"", "guestVm.storage.volume.keyFile must be")]
    [InlineData("storage.volume.keyFile", "\"/etc/luks.key\"", "guestVm.storage.volume.keyFile must be")]
    [InlineData("storage.volume.keyFile", "\"/etc/ssh/luks.key\"", "guestVm.storage.volume.keyFile must not be")]
    [InlineData("storage.volume.keyFile", "\"/etc/sudoers.d/luks\"", "guestVm.storage.volume.keyFile must not be")]
    [InlineData("storage.volume.keyFile", "\"/etc/systemd/system/luks.service\"", "guestVm.storage.volume.keyFile must not be")]
    [InlineData("network.bridge", "\"a-name-that-is-too-long\"", "guestVm.network.bridge must be")]
    [InlineData("network.address", "\"172.30.5.0/24\"", "guestVm.network.address must be")]
    [InlineData("network.address", "\"172.30.5.10/24\"", "guestVm.network.address must be")]
    [InlineData("network.address", "\"172.30.5.255/24\"", "guestVm.network.address must be")]
    [InlineData("network.address", "\"172.30.5.1/16\"", "guestVm.network.address must be")]
    [InlineData("network.address", "\"172.30.05.1/24\"", "guestVm.network.address must be")]
    [InlineData("network.address", "\"198.51.100.1/24\"", "guestVm.network.address must be")]
    [InlineData("network.guestHostNumber", "255", "guestVm.network.guestHostNumber must be")]
    [InlineData("proxy.port", "80", "guestVm.proxy.port must be")]
    [InlineData("proxy.allowedDomains.0", "\"packages.example.org\\nhttp_access allow all\"", "guestVm.proxy.allowedDomains")]
    [InlineData("proxy.allowedDomains.0", "\"*\"", "guestVm.proxy.allowedDomains")]
    [InlineData("proxy.allowedDomains.0", "\"192.0.2.1\"", "guestVm.proxy.allowedDomains")]
    [InlineData("proxy.domainFiles.0.file", "\"../policy.json\"", "guestVm.proxy.domainFiles[0].file must be")]
    [InlineData("guest.user", "\"root:0\"", "guestVm.guest.user must be")]
    [InlineData("guest.cloudInit", "\"/etc/shadow\"", "guestVm.guest.cloudInit must be")]
    [InlineData("guest.sshPort", "0", "guestVm.guest.sshPort must be")]
    [InlineData("guest.firstBootMinutes", "0", "guestVm.guest.firstBootMinutes must be")]
    [InlineData("guest.includes.0.sha256", "\"abc\"", "guestVm.guest.includes[0].sha256 must be")]
    [InlineData("guest.includes.0.variable", "\"sshKey\"", "guestVm.guest.includes[0].variable must be")]
    [InlineData("access.directory", "\"/tmp/keys\"", "guestVm.access.directory must be")]
    [InlineData("access.directory", null, "is not valid at $.guestVm.access")]
    [InlineData("access", null, "is not valid at $.guestVm")]
    [InlineData("token.repositories", "[]", "guestVm.token.repositories must name")]
    [InlineData("token.repositories.0", "\"example/repo\"", "guestVm.token.repositories")]
    [InlineData("token.permissions", "{}", "guestVm.token.permissions must name")]
    [InlineData("token.permissions.contents", "\"owner\"", "guestVm.token.permissions must be")]
    [InlineData("token.permissions.contents", "\"admin\"", "guestVm.token.permissions must be")]
    [InlineData("token.permissions.administration", "\"read\"", "guestVm.token.permissions must be")]
    [InlineData("token.permissions.secrets", "\"read\"", "guestVm.token.permissions must be")]
    [InlineData("token.permissions.workflows", "\"write\"", "guestVm.token.permissions must be")]
    [InlineData("token.permissions.organization_plan", "\"read\"", "guestVm.token.permissions must be")]
    [InlineData("token.guestFile", "\"token; id\"", "guestVm.token.guestFile must be")]
    [InlineData("incus.image", "\"debian\"", "guestVm.incus.image must")]
    [InlineData("incus.pool", "\"a b\"", "guestVm.incus.pool must be")]
    [InlineData("incus.acl", "\"--force\"", "guestVm.incus.acl must be")]
    [InlineData("incus.fingerprint", "\"latest\"", "guestVm.incus.fingerprint must be")]
    public async Task A_value_outside_its_closed_form_is_refused_with_its_JSON_path(string path, string? json, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(path);
        using var root = ConfiguredRoot.Create(GuestSettings.Configuration(GuestSettings.With(path, json)));

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldNotBeNull().ShouldContain(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("172.30.5.0/24", Refusal)]
    [InlineData("172.30.5.8/29", Refusal)]
    [InlineData("172.30.0.0/16", null)]
    [InlineData("172.30.6.0/24", null)]
    public async Task A_ufw_rule_for_the_network_of_the_bridge_is_refused_with_its_JSON_path(string from, string? expected)
    {
        // Arrange
        using var root = ConfiguredRoot.Create(
            $$"""{ "version": 1, "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }, { "port": "53/udp", "action": "allow", "from": "{{from}}" }] }, "guestVm": {{GuestSettings.With(string.Empty, null)}} }""");

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldBe(expected);
    }

    [LinuxTheory]
    [InlineData("files/vendor.asc", "other", "files/vendor.asc does not have the SHA-256 that guestVm.guest.includes declares.")]
    [InlineData("files/cloud-init.yaml", "#cloud-config\n{{other}}\n", "files/cloud-init.yaml: ")]
    [InlineData("files/cloud-init.yaml", "users: []\n", "files/cloud-init.yaml must start with the line #cloud-config.")]
    [InlineData("files/policy.json", "[]", "files/policy.json must be a JSON object whose property allowedDomains is a list of domain names.")]
    [InlineData("files/policy.json", """{ "allowedDomains": ["a.example.org\nhttp_access allow all"] }""", "files/policy.json: 'a.example.org\\u000Ahttp_access allow all' in allowedDomains is not a domain name")]
    [InlineData("files/policy.json", """{ "allowedDomains": ["a.example.org\u001b[2J"] }""", "files/policy.json: 'a.example.org\\u001B[2J' in allowedDomains is not a domain name")]
    [SupportedOSPlatform("linux")]
    public async Task A_file_of_the_repository_with_other_content_stops_the_run_before_any_program(string file, string content, string message)
    {
        // Arrange
        using GuestScenario host = new();
        host.WriteSource(file, content);

        // Act
        var report = await host.Apply();

        // Assert
        report.Steps[0].Observed.Reason.ShouldNotBeNull().ShouldStartWith(message, StringComparison.Ordinal);
        host.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task Cloud_init_data_that_one_argument_cannot_hold_is_refused()
    {
        // Arrange
        using GuestScenario host = new();
        host.WriteSource("files/cloud-init.yaml", GuestSettings.CloudInit + new string('#', GuestContent.MaxCloudInit - GuestSettings.CloudInit.Length - 1));

        // Act
        var report = await host.Plan();

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("The cloud-init data of the guest is larger than 64 KiB.");
    }

    [Theory]
    [InlineData("/dev/shm/disk")]
    [InlineData("/dev/mqueue/disk")]
    [InlineData("/dev/fd/3")]
    [InlineData("/dev/pts/3")]
    [InlineData("/dev/shm")]
    public async Task A_storage_device_that_any_account_can_create_is_refused(string source)
    {
        // Arrange
        using var root = ConfiguredRoot.Create(GuestSettings.Configuration(
            GuestSettings.With("storage", $$"""{ "rootSize": "40GiB", "persistentMount": "/persist", "source": "{{source}}" }""")));

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldNotBeNull().ShouldContain("guestVm.storage.source must be a block device below /dev, and not in /dev/shm", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_permission_of_the_closed_set_is_accepted()
    {
        // Arrange
        using var root = ConfiguredRoot.Create(GuestSettings.Configuration(GuestSettings.With(
            "token.permissions",
            """{ "contents": "write", "pull_requests": "write", "issues": "read", "metadata": "read", "statuses": "read", "checks": "read", "actions": "read" }""")));

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldBeNull();
    }
}
