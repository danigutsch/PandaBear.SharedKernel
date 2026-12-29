using System.Runtime.Versioning;
using SharedKernel.IO;
using static SharedKernel.Workstation.Tests.Unit.AuthorizedKeysScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which entries <see cref="AuthorizedKeysStep"/> publishes and which it keeps.</summary>
[Trait(TestTraitNames.CapabilityName, "AuthorizedKeys")]
[SupportedOSPlatform("linux")]
public sealed class AuthorizedKeysStepTests
{
    [LinuxFact]
    public async Task A_plan_without_a_directory_reports_the_file_and_changes_nothing()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();

        // Act
        var observation = await StepRun.Plan(scenario.Step(1));

        // Assert
        observation.Descriptions().ShouldBe(["create .ssh/authorized_keys with 1 declared and 0 other entries"]);
        Directory.GetFileSystemEntries(scenario.Home.Home).ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_first_apply_creates_an_owner_only_file_that_needs_no_further_change()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();

        // Act
        var report = await StepRun.Apply(scenario.Step(1));
        var observation = await StepRun.Plan(scenario.Step(1));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
        scenario.Published.ShouldBe(Managed(1));
        scenario.Home.ModeOf(Active).ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Home.ModeOf(".ssh").ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }

    [LinuxFact]
    public async Task A_rotation_replaces_the_managed_entries_and_keeps_the_others_in_place()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled($"# own\n{Entry(8)}\n{Managed(1, 2)}\nrestrict {Entry(9)}");

        // Act
        var report = await StepRun.Apply(scenario.Step(3));

        // Assert
        report.Steps[0].Observed.Descriptions().ShouldBe(["update .ssh/authorized_keys with 1 declared and 2 other entries"]);
        scenario.Published.ShouldBe($"# own\n{Entry(8)}\n{Managed(3)}\nrestrict {Entry(9)}\n");
        var previous = await File.ReadAllTextAsync(scenario.Retained("previous").ShouldHaveSingleItem(), TestContext.Current.CancellationToken);
        previous.ShouldBe($"# own\n{Entry(8)}\n{Managed(1, 2)}\nrestrict {Entry(9)}");
    }

    [LinuxFact]
    public async Task An_unmarked_file_keeps_its_entries_and_a_declared_one_is_not_repeated()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled($"{Entry(1)}\n{Entry(2)}\n");

        // Act
        _ = await StepRun.Apply(scenario.Step(1));

        // Assert
        scenario.Published.ShouldBe($"{Entry(2)}\n{Managed(1)}");
    }

    [LinuxFact]
    public async Task Bytes_of_another_encoding_in_other_lines_are_kept()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(string.Empty);
        byte[] own = [(byte)'#', 0xE9, 0xFF, (byte)'\n'];
        await File.WriteAllBytesAsync(scenario.Home.PathOf(Active), own, TestContext.Current.CancellationToken);

        // Act
        _ = await StepRun.Apply(scenario.Step(1));

        // Assert
        var published = await File.ReadAllBytesAsync(scenario.Home.PathOf(Active), TestContext.Current.CancellationToken);
        published[..own.Length].ShouldBe(own);
    }

    [LinuxFact]
    public async Task Wider_permissions_are_corrected()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        File.SetUnixFileMode(scenario.Home.PathOf(Active), HomeFileModes.OwnerOnly | UnixFileMode.OtherRead);
        File.SetUnixFileMode(scenario.Home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherExecute);

        // Act
        var report = await StepRun.Apply(scenario.Step(1));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.ModeOf(Active).ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Home.ModeOf(".ssh").ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }

    [LinuxTheory]
    [InlineData("other", "The managed entries are marked for another device.")]
    [InlineData("edited", "The managed entries were changed by hand.")]
    [InlineData("no-digest", "The managed entries were changed by hand.")]
    [InlineData("twice", "The file has several marker lines.")]
    public async Task Managed_entries_that_are_not_clear_are_kept(string problem, string message)
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        var installed = problem switch
        {
            "other" => Managed(1).Replace(" desk ", " other ", StringComparison.Ordinal),
            "edited" => Managed(1, 2).Replace(Entry(1), Entry(5), StringComparison.Ordinal),
            "no-digest" => $"# Example authorized_keys v1 desk\n{Entry(1)}\n",
            _ => Managed(1) + Managed(2),
        };
        scenario.WithInstalled(installed);

        // Act
        var report = await StepRun.Apply(scenario.Step(3));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        report.Steps[0].Observed.Reason!.ShouldStartWith(message, StringComparison.Ordinal);
        report.Steps[0].Observed.Reason!.ShouldNotContain("ssh-ed25519", StringComparison.Ordinal);
        scenario.Published.ShouldBe(installed);
    }

    [LinuxTheory]
    [InlineData("link")]
    [InlineData("hard-link")]
    [InlineData("directory")]
    [InlineData("others-writable-file")]
    [InlineData("others-writable-directory")]
    [InlineData("linked-directory")]
    public async Task A_file_that_another_account_or_name_could_change_is_refused(string problem)
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        var outside = scenario.Home.WithInstalled("outside/authorized_keys", Entry(7)).PathOf("outside/authorized_keys");
        scenario.WithInstalled(Entry(1));
        var active = scenario.Home.PathOf(Active);
        var directory = scenario.Home.PathOf(".ssh");
        if (problem is not ("others-writable-file" or "others-writable-directory"))
        {
            File.Delete(active);
        }

        switch (problem)
        {
            case "link":
                File.CreateSymbolicLink(active, outside);
                break;
            case "hard-link":
                File.CreateHardLink(active, outside);
                break;
            case "directory":
                Directory.CreateDirectory(active);
                break;
            case "others-writable-file":
                File.SetUnixFileMode(active, HomeFileModes.OwnerOnly | UnixFileMode.OtherWrite);
                break;
            case "others-writable-directory":
                File.SetUnixFileMode(directory, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherWrite);
                break;
            default:
                Directory.Delete(directory);
                Directory.CreateSymbolicLink(directory, scenario.Home.PathOf("outside"));
                break;
        }

        // Act
        var report = await StepRun.Apply(scenario.Step(1));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        scenario.Home.Installed("outside/authorized_keys").ShouldBe(Entry(7));
    }

    [LinuxFact]
    public async Task A_second_command_does_not_change_a_locked_home_directory()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        using var other = LinuxHeldDirectory.Open(scenario.Home.Home);
        other.TryLock().ShouldBeTrue();

        // Act
        var report = await StepRun.Apply(scenario.Step(1));

        // Assert
        report.Failure()!.ShouldContain("Another command is changing this home directory.", StringComparison.Ordinal);
        Directory.Exists(scenario.Home.PathOf(".ssh")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_file_that_changed_after_it_was_read_is_kept()
    {
        // Arrange
        using AuthorizedKeysScenario scenario = new();
        scenario.WithInstalled(Managed(1));
        InterferingStep step = new(scenario.Step(2), () => scenario.WithInstalled(Managed(1) + Entry(9)));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldBe("error: .ssh/authorized_keys changed after it was read, and was kept. Run the command again.");
        scenario.Published.ShouldBe(Managed(1) + Entry(9));
    }

    [Theory]
    [InlineData("Example", ".recovery", "marker must be")]
    [InlineData("# a\nssh-ed25519", ".recovery", "marker must be")]
    [InlineData("# a ", ".recovery", "marker must be")]
    [InlineData("# a", "../recovery", "recovery must be")]
    [InlineData("# a", "..", "recovery must be")]
    [InlineData("# a", "authorized_keys", "recovery must be")]
    public void A_declaration_that_is_not_usable_is_refused(string marker, string recovery, string expected)
    {
        // Arrange
        AuthorizedKeysDeclaration declaration = new(marker, recovery);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Fact]
    public void Keys_of_another_device_are_refused()
    {
        // Arrange
        InboundKeys keys = new() { Device = "other", AuthorizedKeys = [Entry(1)] };
        Action create = () => _ = new AuthorizedKeysStep(new AuthorizedKeysDeclaration("# a", ".recovery"), keys, "desk", Path.GetTempPath());

        // Act, Assert
        create.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The keys are for another device", StringComparison.Ordinal);
    }
}
