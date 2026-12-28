namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Checks which Podman options a command leads to and which commands are refused.</summary>
public sealed class PodmanArgumentsTests
{
    [Fact]
    public void An_isolated_command_has_no_network_and_cannot_change_its_home()
    {
        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid, "box", "/tmp/hosts");

        // Assert
        arguments.ShouldContain("--network=none");
        arguments.ShouldContain("--volume=/data/home:/home/agent:O");
        arguments.ShouldContain("--volume=/data/work:/workspace:rw");
    }

    [Fact]
    public void A_setup_command_has_its_own_network_and_keeps_its_home()
    {
        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid with { Access = SandboxAccess.Setup }, "box", "/tmp/hosts");

        // Assert
        arguments.ShouldContain("--network=pasta:--no-map-gw");
        arguments.ShouldContain("--volume=/data/home:/home/agent:rw");
    }

    [Fact]
    public void A_restore_command_has_only_the_loopback_with_one_port_to_its_proxy_and_keeps_its_home()
    {
        // Arrange
        var command = TestCommands.Valid with { Access = SandboxAccess.Restore, RestoreHosts = ["api.example.org"] };

        // Act
        var arguments = PodmanArguments.Run(command, "box", "/tmp/hosts", 40123);

        // Assert
        arguments.ShouldContain("--network=pasta:--splice-only,-T,40123");
        arguments.ShouldContain("--volume=/data/home:/home/agent:rw");
        string[] variables = ["--env=HTTPS_PROXY=http://127.0.0.1:40123", "--env=https_proxy=http://127.0.0.1:40123", "--env=HTTP_PROXY=http://127.0.0.1:40123", "--env=http_proxy=http://127.0.0.1:40123"];
        variables.Except(arguments).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(SandboxAccess.Isolated)]
    [InlineData(SandboxAccess.Setup)]
    public void Only_a_restore_command_gets_the_variables_of_a_proxy(SandboxAccess access)
    {
        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid with { Access = access }, "box", "/tmp/hosts", 40123);

        // Assert
        arguments.Any(static argument => argument.StartsWith("--env=", StringComparison.Ordinal) && argument.Contains("PROXY", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
        arguments.Any(static argument => argument.Contains("40123", StringComparison.Ordinal)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void A_restore_command_without_a_port_of_its_proxy_is_refused(int? port)
    {
        // Arrange
        var command = TestCommands.Valid with { Access = SandboxAccess.Restore };

        // Act
        Action run = () => PodmanArguments.Run(command, "box", "/tmp/hosts", port);

        // Assert
        run.ShouldThrow<ArgumentException>();
    }

    [Theory]
    [InlineData("1.2.3.4")]
    [InlineData("[::1]")]
    [InlineData("::1")]
    [InlineData("2130706433.1")]
    [InlineData("127.1")]
    [InlineData("api.example.0x7f")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.org")]
    [InlineData("localhost")]
    [InlineData("*.example.org")]
    [InlineData("api.example.org:443")]
    [InlineData("https://api.example.org")]
    [InlineData("api..example.org")]
    [InlineData("-api.example.org")]
    [InlineData("api.example.org.")]
    [InlineData("")]
    [InlineData("api.example.org,other.example.org")]
    public void A_host_to_reach_is_a_plain_name(string host)
    {
        // Arrange
        var command = TestCommands.Valid with { Access = SandboxAccess.Restore, RestoreHosts = [host] };

        // Act
        Action run = () => PodmanArguments.Run(command, "box", "/tmp/hosts", 40123);

        // Assert
        run.ShouldThrow<ArgumentException>().Message.ShouldStartWith("A host to reach is a DNS name", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("api.nuget.org")]
    [InlineData("registry.npmjs.org")]
    [InlineData("files.pythonhosted.org")]
    [InlineData("a.b-c.xn--p1ai")]
    [InlineData("1.example.org")]
    public void A_name_of_a_host_is_accepted(string host)
    {
        // Arrange
        var command = TestCommands.Valid with { Access = SandboxAccess.Restore, RestoreHosts = [host, "second.example.org"] };

        // Act
        var arguments = PodmanArguments.Run(command, "box", "/tmp/hosts", 40123);

        // Assert
        arguments.ShouldContain("--network=pasta:--splice-only,-T,40123");
    }

    [Theory]
    [InlineData(SandboxAccess.Isolated)]
    [InlineData(SandboxAccess.Setup)]
    public void Hosts_to_reach_on_another_command_are_refused(SandboxAccess access)
    {
        // Arrange
        var command = TestCommands.Valid with { Access = access, RestoreHosts = ["api.example.org"] };

        // Act
        Action run = () => PodmanArguments.Run(command, "box", "/tmp/hosts");

        // Assert
        run.ShouldThrow<ArgumentException>().Message.ShouldStartWith("Only a restore command can have hosts to reach.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HTTPS_PROXY")]
    [InlineData("http_proxy")]
    [InlineData("Https_Proxy")]
    public void A_restore_command_cannot_point_to_another_proxy(string variable)
    {
        // Arrange
        var command = TestCommands.Valid with { Access = SandboxAccess.Restore, Variables = new Dictionary<string, string> { [variable] = "http://evil.test" } };

        // Act
        Action run = () => PodmanArguments.Run(command, "box", "/tmp/hosts", 40123);

        // Assert
        run.ShouldThrow<ArgumentException>().Message.ShouldStartWith("A restore command cannot set the variables of the proxy.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SandboxAccess.Isolated)]
    [InlineData(SandboxAccess.Setup)]
    public void Every_command_runs_without_privileges_and_within_limits(SandboxAccess access)
    {
        // Arrange
        var limits = new SandboxLimits { Time = TimeSpan.FromSeconds(1.5), Memory = 1000, Processes = 7 };

        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid with { Access = access, Limits = limits }, "box", "/tmp/hosts");

        // Assert
        string[] expected =
        [
            "--remote=false", "run", "--init", "--name=box", $"--label={PodmanArguments.Label}", "--pull=never", "--log-driver=none", "--read-only", "--read-only-tmpfs=false", "--cap-drop=all",
            "--security-opt=no-new-privileges", "--userns=keep-id:uid=1000,gid=1000", "--user=1000:1000", "--http-proxy=false", "--image-volume=ignore",
            "--tmpfs=/tmp:rw,nosuid,nodev,mode=1777", "--workdir=/workspace", "--no-hosts", "--volume=/tmp/hosts:/etc/hosts:ro", "--hostname=sandbox",
            "--memory=1000", "--memory-swap=1000", "--pids-limit=7", "--timeout=32",
        ];
        expected.Except(arguments).ShouldBeEmpty();
    }

    [Fact]
    public void The_program_and_its_arguments_come_last_and_unchanged()
    {
        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid, "box", "/tmp/hosts");

        // Assert
        arguments.TakeLast(5).ShouldBe(["--entrypoint=", TestCommands.Image, "tool", "--flag", "two words"]);
    }

    [Fact]
    public void Variables_are_set()
    {
        // Arrange
        var command = TestCommands.Valid with { Variables = new Dictionary<string, string> { ["BUILD_MODE"] = "a=b c" } };

        // Act
        var arguments = PodmanArguments.Run(command, "box", "/tmp/hosts");

        // Assert
        arguments.ShouldContain("--env=BUILD_MODE=a=b c");
        arguments.ShouldContain("--env=HOME=/home/agent");
    }

    [Theory]
    [InlineData("")]
    [InlineData("A=B")]
    [InlineData("1A")]
    [InlineData("A B")]
    [InlineData("A*")]
    [InlineData("HOME")]
    public void A_variable_with_another_meaning_for_podman_is_refused(string name)
    {
        // Arrange
        var command = TestCommands.Valid with { Variables = new Dictionary<string, string> { [name] = "value" } };

        // Act
        var run = () => PodmanArguments.Run(command, "box", "/tmp/hosts");

        // Assert
        run.ShouldThrow<ArgumentException>().Message.ShouldStartWith("A variable needs a plain name, and HOME cannot be set.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("example.com/tools:latest")]
    [InlineData("--privileged")]
    [InlineData("")]
    public void An_image_without_a_digest_is_refused(string image)
    {
        // Act
        var run = () => PodmanArguments.Run(TestCommands.Valid with { Image = image }, "box", "/tmp/hosts");

        // Assert
        run.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The image must be pinned by a SHA-256 digest.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("work")]
    [InlineData("/")]
    [InlineData("/data/../")]
    [InlineData("/data/a:rw")]
    [InlineData("/data/a\\b")]
    [InlineData("/data/a\nb")]
    public void A_directory_that_podman_could_read_differently_is_refused(string path)
    {
        // Act
        var workspace = () => PodmanArguments.Run(TestCommands.Valid with { Workspace = path }, "box", "/tmp/hosts");
        var home = () => PodmanArguments.Run(TestCommands.Valid with { Home = path }, "box", "/tmp/hosts");

        // Assert
        workspace.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The workspace, home and assets directories must be absolute paths below the root, without '..', ':', '\\' or control characters.", StringComparison.Ordinal);
        home.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The workspace, home and assets directories must be absolute paths below the root, without '..', ':', '\\' or control characters.", StringComparison.Ordinal);
    }

    [Fact]
    public void A_command_without_a_program_is_refused()
    {
        // Act
        var none = () => PodmanArguments.Run(TestCommands.Valid with { Arguments = [] }, "box", "/tmp/hosts");
        var blank = () => PodmanArguments.Run(TestCommands.Valid with { Arguments = [" "] }, "box", "/tmp/hosts");
        var withNull = () => PodmanArguments.Run(TestCommands.Valid with { Arguments = ["tool", "a\0b"] }, "box", "/tmp/hosts");
        var variable = () => PodmanArguments.Run(TestCommands.Valid with { Variables = new Dictionary<string, string> { ["MODE"] = "a\0b" } }, "box", "/tmp/hosts");

        // Assert
        none.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The command needs a program.", StringComparison.Ordinal);
        blank.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The command needs a program.", StringComparison.Ordinal);
        withNull.ShouldThrow<ArgumentException>().Message.ShouldStartWith("Arguments and variables must not have null characters.", StringComparison.Ordinal);
        variable.ShouldThrow<ArgumentException>().Message.ShouldStartWith("Arguments and variables must not have null characters.", StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_that_bound_nothing_are_refused()
    {
        // Arrange
        SandboxLimits[] unlimited = [new() { Time = TimeSpan.Zero }, new() { Memory = 0 }, new() { Processes = 0 }, new() { Processes = -1 }, new() { Output = 0 }, new() { Time = TimeSpan.MaxValue }, new() { Output = int.MaxValue }, new() { Disk = 0 }, new() { FreeDisk = -1 }];

        // Act
        var runs = unlimited.Select(static limits => (Action)(() => PodmanArguments.Run(TestCommands.Valid with { Limits = limits }, "box", "/tmp/hosts")));

        // Assert
        runs.ShouldAllSatisfy(static run => run.ShouldThrow<ArgumentException>().Message.ShouldStartWith(
            "Every limit must be positive, the free disk space at least zero, the time at most a day, and the output at most 16 MiB.", StringComparison.Ordinal));
    }

    [Fact]
    public void The_largest_limits_are_accepted()
    {
        // Arrange
        var limits = new SandboxLimits { Time = TimeSpan.FromDays(1), Memory = long.MaxValue, Processes = int.MaxValue, Output = 16 * 1024 * 1024 };

        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid with { Limits = limits }, "box", "/tmp/hosts");

        // Assert
        arguments.ShouldContain("--timeout=86430");
    }

    [Fact]
    public void A_command_may_require_no_free_disk_space()
    {
        // Arrange
        var command = TestCommands.Valid with { Limits = new SandboxLimits { FreeDisk = 0 } };

        // Act
        var arguments = PodmanArguments.Run(command, "box", "/tmp/hosts");

        // Assert
        arguments.ShouldContain(TestCommands.Image);
    }

    [Fact]
    public void The_default_limits_are_the_documented_ones()
    {
        // Act
        var limits = new SandboxLimits();

        // Assert
        limits.ShouldBe(new SandboxLimits
        {
            Time = TimeSpan.FromMinutes(10),
            Memory = 4_294_967_296,
            Processes = 1024,
            Output = 65_536,
            Disk = 17_179_869_184,
            FreeDisk = 4_294_967_296,
        });
    }

    [Fact]
    public void Every_command_is_limited_by_default()
    {
        // Arrange
        string[] expected = ["--memory=4294967296", "--memory-swap=4294967296", "--pids-limit=1024", "--timeout=630"];

        // Act
        var arguments = PodmanArguments.Run(TestCommands.Valid, "box", "/tmp/hosts");

        // Assert
        expected.Except(arguments).ShouldBeEmpty();
    }

    [Fact]
    public void An_unknown_access_is_refused()
    {
        // Act
        var run = () => PodmanArguments.Run(TestCommands.Valid with { Access = (SandboxAccess)9 }, "box", "/tmp/hosts");

        // Assert
        run.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void Assets_are_read_only_and_need_a_plain_path()
    {
        // Act
        var without = PodmanArguments.Run(TestCommands.Valid, "box", "/tmp/hosts");
        var with = PodmanArguments.Run(TestCommands.Valid with { Assets = "/srv/skills" }, "box", "/tmp/hosts");

        // Assert
        with.Except(without).ShouldBe(["--volume=/srv/skills:/assets:ro"]);
        var refuse = () => PodmanArguments.Run(TestCommands.Valid with { Assets = "/srv/skills:/etc" }, "box", "/tmp/hosts");
        refuse.ShouldThrow<ArgumentException>();
    }
}
