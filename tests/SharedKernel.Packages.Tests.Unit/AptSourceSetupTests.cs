using System.Runtime.Versioning;
using static SharedKernel.Packages.Tests.Unit.PackageSetupScenario;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that vendor apt repositories are installed as declared, and only from a key that passed its pin.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class AptSourceSetupTests
{
    private const string Configure = "configure the apt repository vendor";
    private const string Refresh = "refresh the apt package index";

    [LinuxFact]
    public async Task A_new_repository_is_pending_and_a_plan_changes_nothing()
    {
        // Arrange
        using var scenario = WithVendorSource();

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldHavePending(Configure, Refresh);
        plan.IsComplete.ShouldBeTrue();
        plan.Steps.ShouldAllSatisfy(static step => step.Privilege.ShouldBe(PackageChangePrivilege.Elevated));
        scenario.Host.Elevated.ShouldBeEmpty();
        scenario.Host.ReadFile(KeyPath).ShouldBeNull();
    }

    [LinuxFact]
    public async Task Applying_installs_the_key_before_the_list_then_refreshes_and_a_second_run_does_nothing()
    {
        // Arrange
        using var scenario = WithVendorSource();

        // Act
        var report = await scenario.Apply();

        // Assert
        report.ShouldBeComplete();
        scenario.Host.ReadFile(KeyPath).ShouldBe(Key);
        scenario.Host.ReadFile(ListPath).ShouldBe(SourceLine);
        scenario.Host.Elevated.Where(static command => !command.Contains("sha256sum", StringComparison.Ordinal) && !command.Contains("/usr/bin/cp ", StringComparison.Ordinal)).ShouldBe([
            "sudo /usr/bin/rm --force -- /var/lib/apt/lists/packages.example.com_apt_dists_example_InRelease /var/lib/apt/lists/packages.example.com_apt_dists_example_Release",
            "sudo /usr/bin/mktemp --directory -- /var/tmp/apt-bootstrap.XXXXXXXXXX",
            $"sudo /usr/bin/stat --format=%f -- {FakeUbuntu.PrivateDirectory}/vendor.asc {FakeUbuntu.PrivateDirectory}/vendor.list",
            $"sudo /usr/bin/install -D --no-target-directory --owner=root --group=root --mode=0644 -- {FakeUbuntu.PrivateDirectory}/vendor.asc {KeyPath}",
            $"sudo /usr/bin/install -D --no-target-directory --owner=root --group=root --mode=0644 -- {FakeUbuntu.PrivateDirectory}/vendor.list {ListPath}",
            $"sudo /usr/bin/rm --recursive --force -- {FakeUbuntu.PrivateDirectory}",
            "sudo /usr/bin/apt-get --error-on=any update",
        ]);
        var second = await scenario.Apply();
        second.Steps.ShouldBeEmpty();
        second.ShouldBeComplete();
    }

    [LinuxTheory]
    [InlineData(KeyPath, "1000:0:81a4")]
    [InlineData(KeyPath, "0:1000:81a4")]
    [InlineData(KeyPath, "0:0:8180")]
    [InlineData(ListPath, "0:0:81b6")]
    [InlineData(ListPath, "0:0:a1ff")]
    public async Task A_different_owner_mode_or_file_type_is_drift(string path, string status)
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.InstallVendorSource();
        scenario.Host.SetStatus(path, status);

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldHavePending(Configure, Refresh);
    }

    [LinuxTheory]
    [InlineData(KeyPath)]
    [InlineData(ListPath)]
    public async Task Different_content_is_drift_and_is_repaired(string path)
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.InstallVendorSource();
        scenario.Host.SetFile(path, "changed");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.Select(static step => step.Step.Description).ShouldBe([$"{Configure} and replace {path}", Refresh]);
        report.ShouldBeComplete();
    }

    [LinuxFact]
    public async Task A_repository_as_declared_without_an_index_needs_only_a_refresh()
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.InstallVendorSource();
        scenario.Host.Remove(scenario.Host.Index);

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldHavePending(Refresh);
    }

    [LinuxFact]
    public async Task The_older_form_of_the_index_counts()
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.InstallVendorSource();
        scenario.Host.Remove(scenario.Host.Index);
        scenario.Host.SetFile("/var/lib/apt/lists/packages.example.com_apt_dists_example_Release", "index");

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldBeSettled();
    }

    [LinuxFact]
    public async Task A_key_that_differs_from_its_pin_writes_nothing()
    {
        // Arrange
        using var scenario = WithVendorSource("""{"apt":["example-tool"]}""");
        scenario.WriteKey("another key");

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Steps.ShouldBeEmpty();
        scenario.Host.Elevated.ShouldBeEmpty("A package must not come from sources that are not as declared.");
        report.Packages.ShouldHaveSingleItem().Detail.ShouldNotBeNull().ShouldContain("apt sources are not as declared", StringComparison.Ordinal);
        var problem = report.Remaining.Problems.ShouldHaveSingleItem();
        problem.Phase.ShouldBe(PackageSetupPhase.Sources);
        problem.Message.ShouldBe("vendor: the key file files/vendor.asc does not match keySha256.");
    }

    [LinuxFact]
    public async Task An_oversized_or_missing_key_file_is_a_problem_of_the_plan()
    {
        // Arrange
        using var scenario = WithVendorSource();
        File.Delete(scenario.KeyFile);

        // Act
        var missing = await scenario.Plan();
        scenario.WriteKey(new string('x', (64 * 1024) + 1));
        var oversized = await scenario.Plan();

        // Assert
        missing.Problems.ShouldHaveSingleItem().Message.ShouldContain("cannot be read", StringComparison.Ordinal);
        oversized.Problems.ShouldHaveSingleItem().Message.ShouldContain("larger than 64 KiB", StringComparison.Ordinal);
        missing.Steps.Concat(oversized.Steps).ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_linked_key_file_stops_the_run_before_a_program_starts(bool applies)
    {
        // Arrange
        using var scenario = WithVendorSource();
        var target = Path.Combine(scenario.Home, "key");
        File.Move(scenario.KeyFile, target);
        File.CreateSymbolicLink(scenario.KeyFile, target);
        Func<Task> run = applies ? async () => _ = await scenario.Apply() : async () => _ = await scenario.Plan();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Symbolic links are not followed", StringComparison.Ordinal);
        scenario.Host.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_key_file_that_another_account_can_change_during_the_run_is_not_installed()
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.Host.OnFirstCommand = () => File.SetUnixFileMode(scenario.KeyFile, UnixFileMode.UserRead | UnixFileMode.GroupWrite);

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        scenario.Host.Elevated.ShouldBeEmpty();
        report.Remaining.Problems.ShouldHaveSingleItem().Message.ShouldContain("files/vendor.asc must belong to the running account or root", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("ID=other\n")]
    [InlineData("VERSION_CODENAME=\n")]
    [InlineData("VERSION_CODENAME=bad name\n")]
    public async Task A_host_without_a_codename_is_a_problem_of_the_repositories_that_need_it(string release)
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.Host.SetFile("/etc/os-release", release);

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.Steps.ShouldBeEmpty();
        plan.Problems.ShouldHaveSingleItem().Message.ShouldBe("vendor: /etc/os-release names no release codename.");
    }

    [LinuxFact]
    public async Task Refused_elevation_runs_nothing_and_keeps_the_steps_pending()
    {
        // Arrange
        using var scenario = WithVendorSource();

        // Act
        var report = await scenario.Apply(allowElevation: false);

        // Assert
        report.Steps.Select(static step => step.Outcome).ShouldBe([PackageChangeOutcome.ElevationDenied, PackageChangeOutcome.ElevationDenied]);
        report.Remaining.ShouldHavePending(Configure, Refresh);
        report.IsComplete.ShouldBeFalse();
        scenario.Host.Elevated.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("sudo /usr/bin/rm --force")]
    [InlineData("/usr/bin/mktemp")]
    [InlineData("/usr/bin/cp ")]
    [InlineData("sudo /usr/bin/sha256sum")]
    [InlineData("/usr/bin/install ")]
    public async Task A_failed_program_installs_no_list_and_stays_pending(string failing)
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.Host.Failing = failing;

        // Act
        var report = await scenario.Apply();

        // Assert
        report.IsComplete.ShouldBeFalse();
        report.Steps[0].Outcome.ShouldBe(PackageChangeOutcome.Failed);
        report.Steps[0].Detail.ShouldNotBeNull();
        scenario.Host.ReadFile(ListPath).ShouldBeNull();
        report.Remaining.Steps[0].Description.ShouldBe(Configure);
    }

    [LinuxFact]
    public async Task A_staged_file_that_becomes_a_link_is_never_installed()
    {
        // Arrange
        using var scenario = WithVendorSource();
        var changing = Path.Combine(scenario.Home, "changing");
        scenario.Host.BeforeCopy = staged =>
        {
            File.Move(staged[0], changing);
            File.CreateSymbolicLink(staged[0], changing);
        };

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps[0].Outcome.ShouldBe(PackageChangeOutcome.Failed);
        report.Steps[0].Detail.ShouldNotBeNull().ShouldContain("regular file", StringComparison.Ordinal);
        scenario.Host.Elevated.ShouldNotContain(static command => command.Contains("/usr/bin/install ", StringComparison.Ordinal));
        scenario.Host.ReadFile(KeyPath).ShouldBeNull();
        scenario.Host.ReadFile(ListPath).ShouldBeNull();
    }

    [LinuxTheory]
    [InlineData(KeyPath)]
    [InlineData(ListPath)]
    public async Task A_file_with_other_content_at_the_target_is_announced_as_replaced(string path)
    {
        // Arrange
        using var scenario = WithVendorSource();
        scenario.Host.SetFile(path, "another owner's file");

        // Act
        var plan = await scenario.Plan();

        // Assert
        plan.ShouldHavePending($"{Configure} and replace {path}", Refresh);
    }

    [LinuxFact]
    public async Task A_refresh_that_failed_after_a_change_is_still_pending_in_the_next_run()
    {
        // Arrange
        using var scenario = WithVendorSource("""{"apt":["example-tool"]}""");
        scenario.InstallVendorSource();
        scenario.Host.SetFile(KeyPath, "previous key");
        scenario.Host.Failing = "apt-get --error-on=any update";

        // Act
        var report = await scenario.Apply();

        // Assert
        report.Steps.Select(static step => step.Outcome).ShouldBe([PackageChangeOutcome.Applied, PackageChangeOutcome.Failed]);
        report.Packages.ShouldHaveSingleItem().Outcome.ShouldBe(PackageChangeOutcome.Failed);
        report.Remaining.ShouldHavePending(Refresh);
        scenario.Host.Commands.ShouldNotContain(static command => command.Contains(" install -- example-tool", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("https://packages.example.com/", "stable", "packages.example.com_dists_stable_InRelease")]
    [InlineData("https://packages.example.com/a_b/c/", "{codename}", "packages.example.com_a%5fb_c_dists_example_InRelease")]
    public void The_index_has_the_name_that_apt_gives_it(string address, string suite, string expected)
    {
        // Arrange
        var source = new AptSource("vendor", "vendor.gpg", "", address, suite, ["main"]);

        // Act
        var paths = source.IndexPaths("example");

        // Assert
        paths[0].ShouldBe("/var/lib/apt/lists/" + expected);
        source.KeyPath.ShouldBe("/etc/apt/keyrings/vendor.gpg");
    }
}
