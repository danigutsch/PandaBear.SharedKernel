using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="WorkstationConfiguration"/> accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationConfiguration")]
public sealed class WorkstationConfigurationTests
{
    [Fact]
    public async Task Every_section_is_read()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""
            {
              "version": 1,
              "userUnits": { "units": ["example.timer"], "reloadUnits": ["example.service"] },
              "acPower": { "standbySeconds": 0, "hibernateSeconds": 3600, "markerKey": "SOFTWARE\\Example\\PendingPowerActivation" },
              "hyperVFirewall": {
                "vmCreatorId": "aaaaaaaa-1111-2222-3333-444444444444",
                "remoteAddresses": ["198.51.100.0/24"],
                "rules": [{ "name": "example-web", "displayName": "Example web", "acceptedDisplayNames": ["Old"], "protocol": "TCP", "port": "8443" }],
                "localAddressCommand": ["C:\\Example\\overlay.exe", "addresses"]
              },
              "loopbackOrder": { "preferIpv4": true },
              "dynamicPorts": { "start": 49152, "count": 16384 },
              "tailscale": { "unattended": true },
              "fonts": { "files": ["fonts/Example.ttf"] },
              "wslBoot": { "task": "example-boot" },
              "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow", "aliases": ["ExampleWeb"] }] },
              "libvirtNetworks": { "connection": "qemu:///system", "stopped": ["example-net"] },
              "lanRoute": { "prefixFile": ".config/example/lan", "overlayTable": 77, "overlayDevice": "overlay0", "priority": 5000 },
              "podmanPrune": { "olderThanHours": 48, "resources": ["container"] },
              "gitHubCliBridge": { "host": "github.com", "credentialCli": "/opt/example/gh", "cli": "/usr/bin/gh", "shim": "~/bin/gh" },
              "homeFiles": {
                "variables": { "name": "value" },
                "files": [{ "source": "tool", "target": ".local/bin/tool", "kind": "managed", "executable": true, "alias": "t" }],
                "linkDirectory": "bin",
                "links": [{ "name": "other", "target": "/opt/example/other", "mayBeMissing": true }],
                "git": {
                  "recovery": ".example-recovery",
                  "defaults": "defaults",
                  "identity": "identity",
                  "credentials": [{ "address": "https://git.example.invalid", "helper": "helper", "reset": "reset" }],
                  "signingKeys": ["~/.ssh/id_example.pub"]
                }
              },
              "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" },
              "authorizedKeys": { "marker": "# Example authorized_keys v1", "recovery": ".example-recovery" },
              "sshListener": { "port": 2222, "account": "example", "hardening": "ssh/hardening.conf" },
              "engine": {
                "server": { "forbiddenUnits": ["example-relay.service"] },
                "client": {
                  "connection": "example",
                  "user": "example",
                  "host": "127.0.0.1",
                  "port": 2222,
                  "socketPath": "/run/user/1234/podman/podman.sock",
                  "identityFile": "~/.ssh/id_example",
                  "makeDefault": true
                },
                "pipe": { "distribution": "Example", "name": "example_engine", "retiredDockerHosts": ["tcp://127.0.0.1:1234"] },
                "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock",
                  "owner": "engine", "group": "engine-users", "mode": "660",
                  "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" }
              },
              "wsl": {
                "conf": { "boot": { "systemd": "true" } },
                "journal": { "SystemMaxUse": "1G" },
                "health": { "processors": 8, "minMemoryKiB": 1, "maxMemoryKiB": 2, "notifyAddress": "https://notify.example.invalid/topic", "notifyUser": "example" }
              },
              "systemFiles": { "files": [{ "source": "policy.json", "target": "/etc/example/policy.json" }], "updateDconf": true, "otherTargets": ["/etc/example/policy.json"] },
              "dconf": { "settings": { "/org/example/theme": "'dark'" } },
              "account": { "loginShell": "/usr/bin/example-shell", "groups": ["docker"], "acknowledgedGroups": ["docker"] },
              "systemdDropIns": { "files": [{ "unit": "a.slice", "name": "a.conf", "settings": { "Slice": { "MemoryMax": "1G" } } }], "acknowledgedUnits": ["a.slice"] },
              "markerFiles": { "paths": ["/etc/containers/nodocker"] },
              "cpuPackages": { "vendors": { "GenuineIntel": "intel-microcode" } },
              "documents": { "sshClient": { "file": "hosts/example.sops.json", "member": "sshHosts" }, "authorizedKeys": { "file": "hosts/keys.sops.json" } },
              "privateFiles": {
                "receipt": "receipt",
                "files": [
                  { "target": "identity", "format": "git-identity", "member": "git", "signingKeys": ["~/.ssh/id_example.pub"] },
                  { "target": "settings.json", "format": "json-member", "member": "service.token", "name": "token" }
                ]
              },
              "gitCredentials": {
                "receipt": "credentials-receipt",
                "credentials": [{ "address": "https://forge.example.invalid:8443", "userName": "someone", "member": "service.token" }]
              }
            }
            """);

        // Act
        var configuration = await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.UserUnits!.ReloadUnits.ShouldBe(["example.service"]);
        configuration.AcPower!.HibernateSeconds.ShouldBe(3600u);
        configuration.HyperVFirewall!.Rules.ShouldHaveSingleItem().AcceptedDisplayNames.ShouldBe(["Old"]);
        configuration.LoopbackOrder!.PreferIpv4.ShouldBeTrue();
        configuration.DynamicPorts!.Count.ShouldBe(16384);
        configuration.Tailscale!.Unattended.ShouldBeTrue();
        configuration.WslBoot!.Task.ShouldBe("example-boot");
        configuration.Fonts!.Files.ShouldBe(["fonts/Example.ttf"]);
        configuration.Ufw!.Rules.ShouldHaveSingleItem().Aliases.ShouldBe(["ExampleWeb"]);
        configuration.LibvirtNetworks!.Stopped.ShouldBe(["example-net"]);
        var lanRoute = configuration.LanRoute.ShouldNotBeNull();
        (lanRoute.PrefixFile, lanRoute.OverlayTable, lanRoute.OverlayDevice, lanRoute.Priority).ShouldBe((".config/example/lan", 77, "overlay0", 5000));
        configuration.PodmanPrune!.OlderThanHours.ShouldBe(48);
        configuration.GitHubCliBridge!.Shim.ShouldBe("~/bin/gh");
        configuration.HomeFiles!.Files.ShouldHaveSingleItem().Alias.ShouldBe("t");
        configuration.HomeFiles.Links.ShouldHaveSingleItem().Name.ShouldBe("other");
        configuration.HomeFiles.Links[0].MayBeMissing.ShouldBeTrue();
        configuration.HomeFiles.Variables["name"].ShouldBe("value");
        configuration.SshClient!.KnownHosts.ShouldBe("example_hosts");
        configuration.AuthorizedKeys!.Recovery.ShouldBe(".example-recovery");
        configuration.SshListener!.Port.ShouldBe(2222);
        configuration.Engine!.Server!.ForbiddenUnits.ShouldBe(["example-relay.service"]);
        configuration.Engine.Client!.Port.ShouldBe(2222);
        configuration.Engine.Client.MakeDefault.ShouldBeTrue();
        (configuration.Engine.Pipe!.Distribution, configuration.Engine.Pipe.Name).ShouldBe(("Example", "example_engine"));
        var local = configuration.Engine.Local.ShouldNotBeNull();
        (local.Docker, local.SocketPath, local.Owner, local.Group, local.Mode).ShouldBe(("/opt/example/bin/docker", "/var/run/example.sock", "engine", "engine-users", "660"));
        (local.ComposePlugin, local.MinimumComposeVersion).ShouldBe(("~/.docker/cli-plugins/docker-compose", "2.18"));
        configuration.Engine.Pipe.RetiredDockerHosts.ShouldBe(["tcp://127.0.0.1:1234"]);
        configuration.Wsl!.Conf["boot"]["systemd"].ShouldBe("true");
        configuration.Wsl.Journal["SystemMaxUse"].ShouldBe("1G");
        configuration.Wsl.Health!.NotifyUser.ShouldBe("example");
        configuration.SystemFiles!.UpdateDconf.ShouldBeTrue();
        configuration.HomeFiles.Git!.Credentials.ShouldHaveSingleItem().Reset.ShouldBe("reset");
        configuration.HomeFiles.Git.SigningKeys.ShouldBe(["~/.ssh/id_example.pub"]);
        configuration.PrivateFiles!.Files[1].Name.ShouldBe("token");
        configuration.GitCredentials!.Credentials[0].Address.ShouldBe("https://forge.example.invalid:8443");
        configuration.Dconf!.Settings["/org/example/theme"].ShouldBe("'dark'");
        configuration.Account!.AcknowledgedGroups.ShouldBe(["docker"]);
        configuration.SystemdDropIns!.Files.ShouldHaveSingleItem().Settings["Slice"]["MemoryMax"].ShouldBe("1G");
        configuration.SystemdDropIns.AcknowledgedUnits.ShouldBe(["a.slice"]);
        configuration.MarkerFiles!.Paths.ShouldBe(["/etc/containers/nodocker"]);
        configuration.CpuPackages!.Vendors["GenuineIntel"].ShouldBe("intel-microcode");
        configuration.Documents!.SshClient!.Member.ShouldBe("sshHosts");
        configuration.Documents.AuthorizedKeys!.File.ShouldBe("hosts/keys.sops.json");
        configuration.Documents.PrivateFiles.ShouldBeNull();
    }

    [LinuxTheory]
    [InlineData(".config/sharedkernel-workstation.json", ".config/sharedkernel-workstation.json must belong")]
    [InlineData(".config", ".config must belong")]
    [InlineData("", "the root of the repository must belong")]
    [SupportedOSPlatform("linux")]
    public async Task A_configuration_that_another_account_can_change_is_not_trusted(string path, string reason)
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");
        var before = await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);
        File.SetUnixFileMode(Path.Join(root.Path, path), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherWrite);
        Func<Task> read = async () => await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        before.Ufw.ShouldBeNull();
        exception.Message.ShouldBe(
            $".config/sharedkernel-workstation.json decides which programs run, what an elevated command does, or where a secret goes, so {reason} to the running account or root, and neither its group nor others may write to it.");
    }

    [Fact(SkipType = typeof(PrivateGroupProbe), SkipUnless = nameof(PrivateGroupProbe.IsPresent), Skip = PrivateGroupProbe.Reason)]
    [SupportedOSPlatform("linux")]
    public async Task A_checkout_that_only_the_private_group_of_the_account_can_change_is_trusted()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");
        foreach (var path in new[] { "", ".config", WorkstationConfiguration.RelativePath })
        {
            var full = Path.Join(root.Path, path);
            File.SetUnixFileMode(full, File.GetUnixFileMode(full) | UnixFileMode.GroupWrite);
        }

        // Act
        var configuration = await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.Ufw.ShouldBeNull();
    }

    [UnixFact]
    public async Task A_trusted_configuration_is_read_on_every_unix()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1, "podmanPrune": { "olderThanHours": 1, "resources": ["image"] } }""");

        // Act
        var configuration = await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(root.Path), TestContext.Current.CancellationToken);

        // Assert
        configuration.PodmanPrune!.OlderThanHours.ShouldBe(1);
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_trusted_configuration_is_not_reached_through_a_link()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");
        var file = Path.Join(root.Path, WorkstationConfiguration.RelativePath);
        File.Move(file, file + ".other");
        File.CreateSymbolicLink(file, file + ".other");
        Func<Task> read = async () => await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrowAssignableTo<IOException>();

        // Assert
        exception.Message.ShouldNotBeEmpty();
    }

    [LinuxTheory]
    [InlineData(".config/sharedkernel-workstation.json")]
    [InlineData(".config")]
    [SupportedOSPlatform("linux")]
    public async Task A_trusted_configuration_that_is_missing_is_named(string path)
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");
        Directory.Move(Path.Join(root.Path, path), Path.Join(root.Path, "moved"));
        Func<Task> read = async () => await WorkstationConfiguration.ReadTrusted(root.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(".config/sharedkernel-workstation.json does not exist.");
    }

    [Theory]
    [InlineData("", ".config/sharedkernel-workstation.json: $.wsl.conf.boot.command can run a program as root at every start of the distribution, which needs allowBootCommand.")]
    [InlineData(""", "allowBootCommand": true""", null)]
    public async Task A_command_of_the_start_needs_the_named_permission(string permission, string? expected)
    {
        // Arrange
        using var root = ConfiguredRoot.Create($$"""{ "version": 1, "wsl": { "conf": { "boot": { "command": "example" } }{{permission}} } }""");

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData("", ".config/sharedkernel-workstation.json: $.wsl.conf.user.default makes root the default user of the distribution, which needs allowRootUser.")]
    [InlineData(""", "allowRootUser": true""", null)]
    public async Task Root_as_the_default_user_needs_the_named_permission(string permission, string? expected)
    {
        // Arrange
        using var root = ConfiguredRoot.Create($$"""{ "version": 1, "wsl": { "conf": { "user": { "default": "root" } }{{permission}} } }""");

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        problem.ShouldBe(expected);
    }

    [Fact]
    public async Task A_section_that_the_file_leaves_out_is_null()
    {
        // Arrange
        using var root = ConfiguredRoot.Create("""{ "version": 1 }""");

        // Act
        var configuration = await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.UserUnits.ShouldBeNull();
        configuration.GitHubCliBridge.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{ "version": 2 }""", "$.version must be 1.")]
    [InlineData("""{ "version": 1, "userUnits": { "units": ["a.timer", "a.timer"] } }""", "$.userUnits.units lists a.timer more than once.")]
    [InlineData("""{ "version": 1, "userUnits": { "units": [null] } }""", "$.userUnits.units[0]")]
    [InlineData("""{ "version": 1, "ufw": { "rules": [null] } }""", "$.ufw.rules[0]")]
    [InlineData("""{ "version": 1, "ufw": { "rules": [{ "port": "x", "action": "allow" }] } }""", "$.ufw.rules[0].port must be")]
    [InlineData("""{ "version": 1, "ufw": { "rules": [{ "port": "53/udp", "action": "allow", "interface": "sandboxbr0" }] } }""", "interface")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "../a", "overlayTable": 77, "overlayDevice": "overlay0", "priority": 5000 } }""", "$.lanRoute.prefixFile must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 0, "overlayDevice": "overlay0", "priority": 5000 } }""", "$.lanRoute.overlayTable must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 253, "overlayDevice": "overlay0", "priority": 5000 } }""", "$.lanRoute.overlayTable must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 254, "overlayDevice": "overlay0", "priority": 5000 } }""", "$.lanRoute.overlayTable must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 255, "overlayDevice": "overlay0", "priority": 5000 } }""", "$.lanRoute.overlayTable must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "overlay-device-0", "priority": 5000 } }""", "$.lanRoute.overlayDevice must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "-a", "priority": 5000 } }""", "$.lanRoute.overlayDevice must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "a-name-that-is-too-long", "priority": 5000 } }""", "$.lanRoute.overlayDevice must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "overlay0", "priority": 0 } }""", "$.lanRoute.priority must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "overlay0", "priority": 32766 } }""", "$.lanRoute.priority must be")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "overlay0" } }""", "is not valid at $.lanRoute")]
    [InlineData("""{ "version": 1, "lanRoute": { "prefixFile": "a", "overlayTable": 77, "overlayDevice": "overlay0", "priority": 5000, "prefix": "10.20.30.0/24" } }""", "prefix")]
    [InlineData("""{ "version": 1, "loopbackOrder": { "preferIpv4": false } }""", "$.loopbackOrder.preferIpv4 must be true")]
    [InlineData("""{ "version": 1, "loopbackOrder": {} }""", "is not valid at $.loopbackOrder")]
    [InlineData("""{ "version": 1, "dynamicPorts": { "start": 1024, "count": 16384 } }""", "$.dynamicPorts.start must be")]
    [InlineData("""{ "version": 1, "dynamicPorts": { "start": 65536, "count": 255 } }""", "$.dynamicPorts.start must be")]
    [InlineData("""{ "version": 1, "dynamicPorts": { "start": 49152, "count": 254 } }""", "$.dynamicPorts.count must be")]
    [InlineData("""{ "version": 1, "dynamicPorts": { "start": 49152, "count": 16385 } }""", "$.dynamicPorts.count must be")]
    [InlineData("""{ "version": 1, "dynamicPorts": { "start": 49152 } }""", "is not valid at $.dynamicPorts")]
    [InlineData("""{ "version": 1, "tailscale": { "unattended": false } }""", "$.tailscale.unattended must be true")]
    [InlineData("""{ "version": 1, "tailscale": {} }""", "is not valid at $.tailscale")]
    [InlineData("""{ "version": 1, "wslBoot": { "task": "" } }""", "$.wslBoot.task must have")]
    [InlineData("""{ "version": 1, "wslBoot": { "task": "a\\b" } }""", "$.wslBoot.task must have")]
    [InlineData("""{ "version": 1, "fonts": { "files": [] } }""", "$.fonts.files must name at least one font")]
    [InlineData("""{ "version": 1, "fonts": { "files": ["../Example.ttf"] } }""", "$.fonts.files[0] must be the path")]
    [InlineData("""{ "version": 1, "fonts": { "files": ["fonts/Example.exe"] } }""", "$.fonts.files[0] must be the path")]
    [InlineData("""{ "version": 1, "fonts": { "files": ["a/Example.ttf", "b/example.ttf"] } }""", "$.fonts.files has two files for the entry")]
    [InlineData("""{ "version": 1, "acPower": { "standbySeconds": 0, "hibernateSeconds": 0 } }""", "is not valid at $.acPower")]
    [InlineData("""{ "version": 1, "homeFiles": { "files": [{ "source": "../a", "target": "a", "kind": "managed" }] } }""", "$.homeFiles.files[0].source must be")]
    [InlineData("""{ "version": 1, "sshClient": { "fragment": "config", "knownHosts": "a" } }""", "$.sshClient.fragment must be")]
    [InlineData("""{ "version": 1, "authorizedKeys": { "marker": "# a" } }""", "is not valid at $.authorizedKeys")]
    [InlineData("""{ "version": 1, "sshListener": { "port": 0, "account": "a", "hardening": "a" } }""", "$.sshListener.port must be")]
    [InlineData("""{ "version": 1, "engine": { "server": { "forbiddenUnits": ["-a"] } } }""", "$.engine.server.forbiddenUnits[0] must be")]
    [InlineData("""{ "version": 1, "engine": { "client": { "connection": "a", "user": "a", "host": "a", "socketPath": "a", "identityFile": "/a" } } }""", "$.engine.client.socketPath must be")]
    [InlineData("""{ "version": 1, "engine": { "client": { "connection": "a" } } }""", "is not valid at $.engine.client")]
    [InlineData("""{ "version": 1, "engine": { "pipe": { "distribution": "a" } } }""", "$.engine.pipe.distribution needs engine.client")]
    [InlineData("""{ "version": 1, "engine": { "pipe": { "distribution": "-a" } } }""", "$.engine.pipe.distribution must be")]
    [InlineData("""{ "version": 1, "engine": { "pipe": { "distribution": "a", "name": "a b" } } }""", "$.engine.pipe.name must be")]
    [InlineData("""{ "version": 1, "engine": { "pipe": { "distribution": "a", "retiredDockerHosts": [""] } } }""", "$.engine.pipe.retiredDockerHosts[0] must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "engine-users", "mode": "660", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.docker must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/a/../b", "owner": "engine", "group": "engine-users", "mode": "660", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.socketPath must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "-a", "group": "engine-users", "mode": "660", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.owner must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "a|b", "mode": "660", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.group must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "engine-users", "mode": "666", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.mode must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "engine-users", "mode": "0660", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.mode must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "engine-users", "mode": "060", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.mode must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "engine-users", "mode": "660", "composePlugin": ".docker/cli-plugins/docker-compose", "minimumComposeVersion": "2.18" } } }""", "$.engine.local.composePlugin must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/opt/example/bin/docker", "socketPath": "/var/run/example.sock", "owner": "engine", "group": "engine-users", "mode": "660", "composePlugin": "~/.docker/cli-plugins/docker-compose", "minimumComposeVersion": "v2" } } }""", "$.engine.local.minimumComposeVersion must be")]
    [InlineData("""{ "version": 1, "engine": { "local": { "docker": "/a" } } }""", "is not valid at $.engine.local")]
    [InlineData("""{ "version": 1, "wsl": { "journal": { "Storage": "none" } } }""", "$.wsl.journal.Storage must be")]
    [InlineData("""{ "version": 1, "wsl": { "health": { "processors": 0 } } }""", "$.wsl.health.processors must be")]
    [InlineData("""{ "version": 1, "systemFiles": { "files": [null] } }""", "$.systemFiles.files[0].source is missing.")]
    [InlineData("""{ "version": 1, "systemFiles": { "files": [{ "source": "a", "target": "/etc/a" }], "allowOtherTargets": true } }""", "allowOtherTargets")]
    [InlineData("""{ "version": 1, "dconf": { "settings": { "/org/example/key": "dark" } } }""", "$.dconf.settings./org/example/key must be")]
    [InlineData("""{ "version": 1, "account": { "groups": ["docker"] } }""", "$.account.groups names docker, which")]
    [InlineData("""{ "version": 1, "systemdDropIns": { "files": [null] } }""", "$.systemdDropIns.files[0].unit is missing.")]
    [InlineData("""{ "version": 1, "systemdDropIns": { "files": [{ "unit": "a.service", "name": "a.conf", "settings": { "Service": null } }] } }""", "$.systemdDropIns.files[0].settings must have")]
    [InlineData("""{ "version": 1, "markerFiles": { "paths": ["/etc/a"] } }""", "$.markerFiles.paths[0] must be")]
    [InlineData("""{ "version": 1, "cpuPackages": { "vendors": { "A": null } } }""", "$.cpuPackages.vendors.A must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "../a.sops.json" } } }""", "$.documents.sshClient.file must be")]
    [InlineData("""{ "version": 1, "documents": { "privateFiles": { "file": "a.sops.yaml" } } }""", "$.documents.privateFiles.file must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "hosts/a.json" } } }""", "$.documents.sshClient.file must be the path of a JSON file whose name matches *.sops.*,")]
    [InlineData("""{ "version": 1, "documents": { "privateFiles": { "file": "a.sops.x/.sops.json" } } }""", "$.documents.privateFiles.file must be")]
    [InlineData("""{ "version": 1, "documents": { "authorizedKeys": { "file": "a.sops.json", "member": " " } } }""", "$.documents.authorizedKeys.member must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "member": "a..b" } } }""", "$.documents.sshClient.member must be 1 to 8 member names with . between them.")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "member": ".a" } } }""", "$.documents.sshClient.member must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "member": "a." } } }""", "$.documents.sshClient.member must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "member": "a. .b" } } }""", "$.documents.sshClient.member must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "member": "a.b.c.d.e.f.g.h.i" } } }""", "$.documents.sshClient.member must be")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "member": "a" } } }""", "$.documents.sshClient.file must be set, or vaultItem, and not both.")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "vaultItem": "a" } } }""", "$.documents.sshClient.file must be set, or vaultItem, and not both.")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "vaultItem": "a", "member": "b" } } }""", "$.documents.sshClient.member applies only to file.")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "wholeItem": true } } }""", "$.documents.sshClient.wholeItem applies only to vaultItem.")]
    [InlineData("""{ "version": 1, "documents": { "sshClient": { "vaultItem": "a'b" } } }""", "$.documents.sshClient.vaultItem must be one line")]
    [InlineData("""{ "version": 1, "documents": { "homeFiles": { "file": "a.sops.json" } } }""", "homeFiles")]
    [InlineData("""{ "version": 1, "podmanMachine": { "program": "/opt/example/bin/podman" } }""", "podmanMachine")]
    [InlineData("""{ "version": 1, "unknown": {} }""", "unknown")]
    [InlineData("""{ "version": 1, "podmanPrune": { "olderThanHours": 1, "resources": [], "all": true } }""", "all")]
    public async Task A_file_that_is_not_valid_names_the_file_and_the_problem(string content, string problem)
    {
        // Arrange
        using var root = ConfiguredRoot.Create(content);
        Func<Task> read = async () => await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(".config/sharedkernel-workstation.json", StringComparison.Ordinal);
        exception.Message.ShouldContain(problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ssh hosts")]
    [InlineData("darwin.sshHosts")]
    [InlineData("a.b.c.d.e.f.g.h")]
    public async Task The_member_of_a_document_is_a_name_or_a_path_of_at_most_8_names(string member)
    {
        // Arrange
        using var root = ConfiguredRoot.Create($$"""{ "version": 1, "documents": { "sshClient": { "file": "a.sops.json", "member": "{{member}}" } } }""");

        // Act
        var configuration = await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.Documents!.SshClient!.Member.ShouldBe(member);
    }

    [Theory]
    [InlineData(1024, "valid")]
    [InlineData(1025, ".config/sharedkernel-workstation.json: $.documents.sshClient.file must have at most 1024 characters.")]
    public async Task The_path_of_a_document_has_a_longest_length(int length, string expected)
    {
        // Arrange
        const string end = ".sops.json";
        using var root = ConfiguredRoot.Create($$"""{ "version": 1, "documents": { "sshClient": { "file": "{{new string('a', length - end.Length)}}{{end}}" } } }""");

        // Act
        var problem = await ConfiguredRoot.Problem(root.Path);

        // Assert
        var answer = problem ?? "valid";
        answer.ShouldBe(expected);
    }
}
