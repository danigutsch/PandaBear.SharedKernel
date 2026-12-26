using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="EngineClientStep"/> keeps its Podman connection, and what stops it before a change.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EngineClientStepTests
{
    private const string OtherAddress = "ssh://example@old.example.invalid:22/run/user/1234/podman/podman.sock";

    [Fact]
    public async Task An_apply_adds_the_connection_and_is_then_satisfied()
    {
        // Arrange
        using var account = new EngineClientScenario().With("work", isDefault: true);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        account.Changes.ShouldBe([account.Add]);
        await StepRun.ShouldBeSatisfied(account.Step());
    }

    [Fact]
    public async Task Every_value_is_an_argument_of_its_own()
    {
        // Arrange
        using EngineClientScenario account = new();

        // Act
        _ = await StepRun.Apply(account.Step());

        // Assert
        account.Runner.Runs.ShouldHaveSingleItem(static run => run.Arguments[2] == "add").Arguments.ShouldBe(
            ["system", "connection", "add", "--identity", account.Identity, "example", EngineClientScenario.Address]);
    }

    [Fact]
    public async Task A_plan_changes_nothing()
    {
        // Arrange
        using var account = new EngineClientScenario().With("work", isDefault: true);

        // Act
        var observation = await StepRun.Plan(account.Step(EngineClientScenario.Declaration(makeDefault: true)));

        // Assert
        observation.Descriptions().ShouldBe(
            [$"add the Podman connection example to {EngineClientScenario.Address}", "make example the default Podman connection instead of work"]);
        account.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declared_default_is_selected_by_a_command_of_its_own()
    {
        // Arrange
        using var account = new EngineClientScenario().With("work", isDefault: true);

        // Act
        var report = await StepRun.Apply(account.Step(EngineClientScenario.Declaration(makeDefault: true)));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        account.Changes.ShouldBe([account.Add, "default example"]);
    }

    [Fact]
    public async Task An_existing_connection_becomes_the_default_without_being_replaced()
    {
        // Arrange
        using var account = new EngineClientScenario().With();

        // Act
        var report = await StepRun.Apply(account.Step(EngineClientScenario.Declaration(makeDefault: true)));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        account.Changes.ShouldBe(["default example"]);
    }

    [Theory]
    [InlineData(OtherAddress, OtherAddress)]
    [InlineData("ssh://example:hidden@old.example.invalid:22/podman.sock", "ssh://example:***@old.example.invalid:22/podman.sock")]
    [InlineData("tcp://192.0.2.1:2376", "tcp://192.0.2.1:2376")]
    [InlineData(null, "no address")]
    public async Task A_connection_with_another_address_is_shown_with_both_and_without_a_password(string? stored, string shown)
    {
        // Arrange
        using var account = new EngineClientScenario().With(uri: stored);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Descriptions().ShouldBe([$"replace the Podman connection example: {shown} becomes {EngineClientScenario.Address}"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_replaced_connection_keeps_whether_it_is_the_default(bool isDefault)
    {
        // Arrange
        using var account = new EngineClientScenario().With("work", isDefault: !isDefault).With(uri: OtherAddress, isDefault: isDefault);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        account.Changes.ShouldBe(isDefault ? ["remove example", account.Add, "default example"] : ["remove example", account.Add]);
    }

    [Fact]
    public async Task Another_identity_file_replaces_the_connection()
    {
        // Arrange
        using var account = new EngineClientScenario().With(identity: "/example/other");

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(
            [$"replace the Podman connection example to {EngineClientScenario.Address}, which names another identity file"]);
    }

    [Theory]
    [InlineData("machine")]
    [InlineData("read-only")]
    public async Task A_connection_that_the_account_does_not_own_blocks_the_step(string changed)
    {
        // Arrange
        using var account = new EngineClientScenario().With(changed: changed);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldStartWith("The Podman connection example belongs to a Podman machine", StringComparison.Ordinal);
        account.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_connection_that_changes_after_the_plan_is_kept()
    {
        // Arrange
        using EngineClientScenario account = new();
        account.AfterFirstList = () => account.With(uri: OtherAddress);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Failure().ShouldBe("error: The Podman connection example changed after it was read, and was kept. Run the command again.");
        account.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("null", true)]
    [InlineData("hidden {", false)]
    [InlineData("""{ "Name": "hidden" }""", false)]
    public async Task A_list_that_cannot_be_read_blocks_the_step_without_quoting_it(string printed, bool isList)
    {
        // Arrange
        using EngineClientScenario account = new() { Printed = printed };

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldBe(isList ? null : "podman system connection list printed no list of connections that can be read.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Without_a_pinned_server_key_the_step_never_starts_podman(bool hasFile)
    {
        // Arrange
        using var account = new EngineClientScenario().Knows(EngineClientScenario.Pin("[server.example.invalid]:2223"));
        if (!hasFile)
        {
            File.Delete(account.Home.PathOf(EngineClientScenario.KnownHosts));
        }

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldStartWith(".ssh/known_hosts has no key of [server.example.invalid]:2222", StringComparison.Ordinal);
        account.Runner.Runs.ShouldBeEmpty();
        File.Exists(account.Home.PathOf(EngineClientScenario.KnownHosts)).ShouldBe(hasFile);
    }

    [Fact]
    public async Task An_installed_connection_without_a_pinned_server_key_is_blocked_too()
    {
        // Arrange
        using var account = new EngineClientScenario().With().Knows(string.Empty);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldStartWith(".ssh/known_hosts has no key of", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_revoked_server_key_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Knows($"{EngineClientScenario.Pin()}\n@revoked {EngineClientScenario.Pin("*")}\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldStartWith(".ssh/known_hosts revokes a key of [server.example.invalid]:2222", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pin_that_goes_after_the_plan_keeps_the_connection()
    {
        // Arrange
        using var account = new EngineClientScenario().With(uri: OtherAddress);
        account.AfterFirstList = () => account.Knows(string.Empty);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Failure().ShouldStartWith("error: .ssh/known_hosts has no key of", StringComparison.Ordinal);
        account.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("server.example.invalid", 1)]
    [InlineData("[server.example.invalid]:22", 0)]
    public async Task The_port_22_is_pinned_without_brackets(string pinned, int runs)
    {
        // Arrange
        using var account = new EngineClientScenario().Knows(EngineClientScenario.Pin(pinned));
        EngineClientDeclaration declaration = new("example", "example", "server.example.invalid", "/run/podman.sock", "~/.ssh/id_example");

        // Act
        _ = await StepRun.Plan(account.Step(declaration));

        // Assert
        account.Runner.Runs.Count.ShouldBe(runs);
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupWrite, false)]
    [InlineData(UnixFileMode.OtherWrite, false)]
    [InlineData(UnixFileMode.GroupRead | UnixFileMode.OtherRead, true)]
    [UnsupportedOSPlatform("windows")]
    public async Task Known_servers_that_another_account_can_change_block_the_step(UnixFileMode added, bool isTrusted)
    {
        // Arrange
        using EngineClientScenario account = new();
        File.SetUnixFileMode(account.Home.PathOf(EngineClientScenario.KnownHosts), HomeFileModes.OwnerOnly | added);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldBe(isTrusted
            ? null
            : "Other accounts can write to .ssh/known_hosts, so its keys are not trusted. Allow only its owner to write to it.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Known_servers_behind_a_link_block_the_step()
    {
        // Arrange
        using EngineClientScenario account = new();
        var path = account.Home.PathOf(EngineClientScenario.KnownHosts);
        File.Move(path, account.Home.PathOf("elsewhere"));
        File.CreateSymbolicLink(path, account.Home.PathOf("elsewhere"));

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain("a symbolic link is not followed", StringComparison.Ordinal);
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_elevated_process_never_starts_the_podman_of_the_path()
    {
        // Arrange
        using EngineClientScenario account = new() { IsElevated = true };

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("podman comes from PATH, so this command does not run with administrator rights. Use an ordinary terminal.");
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_podman_the_step_is_blocked()
    {
        // Arrange
        using EngineClientScenario account = new();
        EngineClientStep step = new(EngineClientScenario.Declaration(), account.Home.Home, null, account.Runner) { IsElevated = false };

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("podman was not found on PATH.");
    }

    [Theory]
    [InlineData("server.example.invalid", "server.example.invalid")]
    [InlineData("192.0.2.1", "192.0.2.1")]
    [InlineData("2001:db8::1", "[2001:db8::1]")]
    public async Task A_host_name_or_an_address_becomes_part_of_the_address(string host, string expected)
    {
        // Arrange
        using var account = new EngineClientScenario().Knows(EngineClientScenario.Pin($"[{host}]:2222"));

        // Act
        var observation = await StepRun.Plan(account.Step(EngineClientScenario.Declaration(host)));

        // Assert
        observation.Descriptions().ShouldBe([$"add the Podman connection example to ssh://example@{expected}:2222/run/user/1234/podman/podman.sock"]);
    }

    [Theory]
    [InlineData("--default", "example", "server.example.invalid", 22, "/run/podman.sock", "~/key", "connection must be")]
    [InlineData("", "example", "server.example.invalid", 22, "/run/podman.sock", "~/key", "connection must be")]
    [InlineData("example", "a:b", "server.example.invalid", 22, "/run/podman.sock", "~/key", "user must be")]
    [InlineData("example", "example", "server.example.invalid/x", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "-server", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "server-", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "server..invalid", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "192.0.2", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "192.0.2.256", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "[2001:db8::1]", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "2001:db8::1%25", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "2001:db8:::1", 22, "/run/podman.sock", "~/key", "host must be")]
    [InlineData("example", "example", "server.example.invalid", 0, "/run/podman.sock", "~/key", "port must be")]
    [InlineData("example", "example", "server.example.invalid", 65536, "/run/podman.sock", "~/key", "port must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "run/podman.sock", "~/key", "socketPath must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run/../podman.sock", "~/key", "socketPath must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run//podman.sock", "~/key", "socketPath must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run/podman.sock?a=b", "~/key", "socketPath must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/", "~/key", "socketPath must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run/podman.sock", "~/../key", "identityFile must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run/podman.sock", "key", "identityFile must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run/podman.sock", "/example/../key", "identityFile must be")]
    [InlineData("example", "example", "server.example.invalid", 22, "/run/podman.sock", "/example/a\nb", "identityFile must be")]
    public void An_invalid_declaration_is_refused(string connection, string user, string host, int port, string socket, string identity, string message)
    {
        // Arrange
        EngineClientDeclaration declaration = new(connection, user, host, socket, identity, port);
        Action create = () => _ = new EngineClientStep(declaration, Path.GetFullPath("/example/home"), null, ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_absolute_identity_file_is_named_as_it_is()
    {
        // Arrange
        var path = Path.GetFullPath("/example/keys/id_example");
        EngineClientDeclaration declaration = new("example", "example", "server.example.invalid", "/run/podman.sock", path);

        // Act
        var identity = declaration.IdentityBelow(Path.GetFullPath("/example/home"));

        // Assert
        identity.ShouldBe(path);
        declaration.Address.ShouldBe("ssh://example@server.example.invalid:22/run/podman.sock");
    }
}
