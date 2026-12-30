using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how another machine is compared and set up through SSH.</summary>
[Trait(TestTraitNames.CapabilityName, "Remote")]
[UnsupportedOSPlatform("windows")]
public sealed class RemoteStepsTests
{
    [UnixFact]
    public async Task A_plan_of_an_empty_machine_names_every_change_and_leaves_nothing_there()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();

        // Act
        var (report, notes) = await scenario.Run(apply: false);

        // Assert
        report.IsBlocked.ShouldBeFalse();
        report.Steps.ShouldNotContain(static step => step.Observed.Kind != ObservationKind.Changes);
        notes.ShouldContain("remote-files: new: global.json");
        notes.ShouldContain("remote-dotnet: the SDK is missing");
        notes.ShouldNotContain(static note => note.Contains("unrelated", StringComparison.Ordinal));
        Directory.GetFileSystemEntries(scenario.Home).ShouldBeEmpty();
        scenario.Leftovers.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task An_apply_sets_up_an_empty_machine_and_a_second_one_finds_nothing_to_change()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();

        // Act
        var (first, _) = await scenario.Run(apply: true);
        var (second, notes) = await scenario.Run(apply: true);

        // Assert
        first.IsComplete.ShouldBeTrue(string.Join('\n', first.Steps.SelectMany(static step => step.Executions).Select(static execution => execution.Detail)));
        second.PlannedCount.ShouldBe(0);
        notes.ShouldBeEmpty();
        File.Exists(scenario.Installed("files/global.json")).ShouldBeTrue();
        File.Exists(scenario.Installed("files/unrelated.txt")).ShouldBeFalse();
        string?[] entries = [.. Directory.GetFileSystemEntries(scenario.Installed(string.Empty)).Select(Path.GetFileName).Order(StringComparer.Ordinal)];
        entries.ShouldBe(["feed", "files"]);
        scenario.Leftovers.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_new_commit_updates_the_files_and_the_tools_and_keeps_the_replaced_files()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        _ = await scenario.Run(apply: true);
        await File.WriteAllTextAsync(scenario.Installed("files/extra"), "x", TestContext.Current.CancellationToken);
        await scenario.Commit("pin", "2");

        // Act
        var (plan, notes) = await scenario.Run(apply: false);
        var (applied, _) = await scenario.Run(apply: true);

        // Assert
        plan.Steps.Select(static step => step.Observed.Kind).ShouldBe(
            [ObservationKind.Changes, ObservationKind.Satisfied, ObservationKind.Changes, ObservationKind.Changes]);
        notes.ShouldBe(["remote-files: changed: profiles/example box/pin", "remote-files: removed: extra", "remote-tools: workstation: another version"]);
        applied.IsComplete.ShouldBeTrue();
        File.Exists(scenario.Installed("files/extra")).ShouldBeFalse();
        File.Exists(scenario.Installed("previous/extra")).ShouldBeTrue();
    }

    [UnixFact]
    public async Task Settings_that_differ_are_reported_and_never_changed()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        _ = await scenario.Run(apply: true);
        await File.WriteAllTextAsync(Path.Join(scenario.Home, "differs"), string.Empty, TestContext.Current.CancellationToken);

        // Act
        var (report, notes) = await scenario.Run(apply: true);

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.IsBlocked.ShouldBeFalse();
        report.Steps[^1].Executions.ShouldHaveSingleItem().Detail!.ShouldContain("Run workstation converge apply on the machine.", StringComparison.Ordinal);
        notes.ShouldBe(["remote-settings: home-files: would write .zshrc"]);
    }

    [UnixFact]
    public async Task Settings_that_cannot_be_compared_block_with_the_reason_of_the_machine()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        _ = await scenario.Run(apply: true);
        await File.WriteAllTextAsync(Path.Join(scenario.Home, "blocked"), string.Empty, TestContext.Current.CancellationToken);

        // Act
        var (report, _) = await scenario.Run(apply: false);

        // Assert
        report.Steps[^1].Observed.Reason.ShouldBe("The check on the machine failed with exit code 2. engine-local: no socket");
    }

    [UnixFact]
    public async Task A_machine_that_does_not_answer_blocks_every_step()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.GoOffline();

        // Act
        var (report, _) = await scenario.Run(apply: true);

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("The SSH connection to example-box failed with exit code 255. ssh: no route");
        report.Steps.ShouldNotContain(static step => step.Observed.Kind != ObservationKind.Blocked);
    }

    [UnixFact]
    public async Task Files_that_arrive_incomplete_replace_nothing()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        _ = await scenario.Run(apply: true);
        await scenario.Commit("pin", "2");
        scenario.CutInput();

        // Act
        var (report, _) = await scenario.Run(apply: true);

        // Assert
        report.Steps[0].Executions.ShouldHaveSingleItem().Detail!.ShouldContain("The files did not arrive complete.", StringComparison.Ordinal);
        var pin = await File.ReadAllTextAsync(scenario.Installed($"files/{RemoteScenario.Profile}/pin"), TestContext.Current.CancellationToken);
        pin.ShouldBe("1");
        Directory.GetFileSystemEntries(scenario.Installed(string.Empty)).Length.ShouldBe(2);
    }

    [UnixFact]
    public async Task A_start_file_that_prints_and_sets_a_search_path_changes_neither_the_result_nor_another_directory()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.UseShellProfile("echo Welcome; CDPATH=${HOME}/work; export CDPATH\n");
        scenario.WriteHome($"work/{RemoteScenario.Directory}/previous/mine", "x");
        _ = await scenario.Run(apply: true);
        await scenario.Commit("pin", "2");

        // Act
        _ = await scenario.Run(apply: true);
        var (report, _) = await scenario.Run(apply: false);

        // Assert
        report.PlannedCount.ShouldBe(0);
        File.Exists(Path.Join(scenario.Home, "work", RemoteScenario.Directory, "previous/mine")).ShouldBeTrue();
        File.Exists(scenario.Installed("files/global.json")).ShouldBeTrue();
    }

    [UnixFact]
    public async Task An_apply_after_an_interrupted_exchange_keeps_the_only_copy()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.WriteHome($"{RemoteScenario.Directory}/previous/mine", "x");

        // Act
        var (report, _) = await scenario.Run(apply: true);

        // Assert
        report.IsComplete.ShouldBeTrue();
        File.Exists(scenario.Installed("previous/mine")).ShouldBeTrue();
    }

    [UnixFact]
    public async Task An_apply_beside_another_one_changes_nothing()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        Directory.CreateDirectory(scenario.Installed("lock"));

        // Act
        var (report, _) = await scenario.Run(apply: true);

        // Assert
        report.Steps[0].Executions.ShouldHaveSingleItem().Detail!.ShouldContain("Another apply still changes this machine.", StringComparison.Ordinal);
        Directory.GetFileSystemEntries(scenario.Installed(string.Empty)).ShouldHaveSingleItem().ShouldEndWith("lock", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task The_files_arrive_as_the_commit_stores_them_without_filters_and_attributes()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        await scenario.Git("config", "filter.decrypt.clean", "sed s/PLAIN/SEALED/");
        await scenario.Git("config", "filter.decrypt.smudge", "sed s/SEALED/PLAIN/");
        scenario.WriteProfile(".gitattributes", "sealed filter=decrypt\nleft-out export-ignore\n");
        scenario.WriteProfile("left-out", "x");
        await scenario.Commit("sealed", "PLAIN\n");

        // Act
        var (report, _) = await scenario.Run(apply: true);

        // Assert
        report.IsComplete.ShouldBeTrue();
        var actual = await File.ReadAllTextAsync(scenario.Installed($"files/{RemoteScenario.Profile}/sealed"), TestContext.Current.CancellationToken);
        actual.ShouldBe("SEALED\n");
        File.Exists(scenario.Installed($"files/{RemoteScenario.Profile}/left-out")).ShouldBeTrue();
    }

    [UnixFact]
    public async Task Sections_that_the_machine_did_not_compare_are_named()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.WriteHome("partial", string.Empty);

        // Act
        var (report, notes) = await scenario.Run(apply: true);

        // Assert
        report.IsComplete.ShouldBeTrue();
        notes.ShouldBe(["remote-settings: ufw: not run by converge"]);
    }

    [UnixFact]
    public async Task A_connection_that_is_lost_leaves_no_files_behind()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.CutInput();
        // WHY: One shell holds both ends until standard error is open, so no signal of a second process can interrupt that open.
        scenario.UseShellProfile("mkfifo \"${directory}/gone\"; exec 3<> \"${directory}/gone\"; exec 2> \"${directory}/gone\"; exec 3>&-; rm \"${directory}/gone\"\n");

        // Act
        _ = await scenario.Run(apply: true);

        // Assert
        scenario.Leftovers.ShouldBeEmpty();
        Directory.GetFileSystemEntries(scenario.Installed(string.Empty)).ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_connection_asks_nothing_and_refuses_an_unknown_host_key()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();

        // Act
        _ = await scenario.Run(apply: false);

        // Assert
        var options = scenario.Options;
        options.ShouldContain("BatchMode=yes");
        options.ShouldContain("StrictHostKeyChecking=yes");
        options.ShouldContain("ForwardAgent=no");
        options.ShouldContain("ControlPath=none");
        options.ShouldContain("VerifyHostKeyDNS=no");
        options[^2..].ShouldBe(["--", "example-box"]);
    }

    [UnixFact]
    public async Task A_link_in_the_place_of_the_files_is_refused()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        Directory.CreateDirectory(scenario.Installed(string.Empty));
        Directory.CreateSymbolicLink(scenario.Installed("files"), scenario.Home);

        // Act
        var (report, _) = await scenario.Run(apply: true);

        // Assert
        report.Steps[0].Observed.Reason!.ShouldEndWith("is not a directory.", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Changes_without_a_commit_are_refused()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.WriteProfile("new file", "x");

        // Act
        Func<Task> create = async () => await scenario.Steps();

        // Assert
        var exception = await create.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldStartWith("Only committed files are sent.", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_link_in_the_profile_is_refused()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        await scenario.CommitLink();

        // Act
        Func<Task> create = async () => await scenario.Steps();

        // Assert
        var exception = await create.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("profiles/example box/link is not an ordinary file with a portable name, so it cannot be sent.");
    }

    [Theory]
    [InlineData("-oProxyCommand=x", "box", "$.remote.host must be a name")]
    [InlineData("user@box", "box", "$.remote.host must be a name")]
    [InlineData("box", "../box", "$.remote.directory must be a relative path")]
    [InlineData("box", "/box", "$.remote.directory must be a relative path")]
    public async Task A_host_or_directory_that_is_not_plain_is_refused(string host, string directory, string problem)
    {
        // Arrange
        using var root = ConfiguredRoot.Create($$"""{ "version": 1, "remote": { "host": "{{host}}", "directory": "{{directory}}" } }""");

        // Act
        var actual = await ConfiguredRoot.Problem(root.Path);

        // Assert
        actual.ShouldNotBeNull().ShouldContain(problem, StringComparison.Ordinal);
    }
}
