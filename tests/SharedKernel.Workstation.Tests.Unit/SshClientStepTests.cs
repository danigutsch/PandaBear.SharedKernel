using System.Diagnostics;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="SshClientStep"/> pins declared hosts and keeps the user's own client configuration.</summary>
[Trait(TestTraitNames.CapabilityName, "SshClient")]
[UnsupportedOSPlatform("windows")]
public sealed class SshClientStepTests
{
    private const string Ssh = "/usr/bin/ssh";
    private const string Pins = ".ssh/example_hosts";
    private const string Fragment = ".ssh/example.conf";
    private const string Config = ".ssh/config";

    private static readonly SshClientDeclaration Declaration = new("example.conf", "example_hosts");
    /// <summary>Gets whether the real SSH client is installed.</summary>
    public static bool HasSsh => HostCapabilities.Require("ssh", File.Exists(Ssh), "ssh is not installed.");

    [UnixFact]
    public async Task An_apply_writes_owner_only_files_and_includes_the_fragment_first()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Config, "Host own\n  User retained\n");
        File.SetUnixFileMode(home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory);
        SshClientStep step = new(Declaration, [TrialSshHost.Create()], home.Home);

        // Act
        var report = await StepRun.Apply(step);
        var observation = await StepRun.Plan(step);

        // Assert
        report.Steps[0].Observed.Descriptions().ShouldBe([$"create {Pins}", $"create {Fragment}", $"update {Config}"]);
        observation.Kind.ShouldBe(ObservationKind.Satisfied, report.Failure() ?? string.Empty);
        home.Installed(Config).ShouldBe("Include example.conf\nHost own\n  User retained\n");
        home.Installed(Pins).ShouldBe(SshClientText.Header + $"trial-key ssh-ed25519 {SshKeys.Ed25519(1)}\ntrial-key ssh-ed25519 {SshKeys.Ed25519(2)}\n");
        string[] files = [Config, Fragment, Pins];
        files.Select(home.ModeOf).ShouldAllSatisfy(static mode => mode.ShouldBe(HomeFileModes.OwnerOnly));
    }

    [UnixFact]
    public async Task A_missing_directory_is_created_for_its_owner_only()
    {
        // Arrange
        using HomeScenario home = new();
        SshClientStep step = new(Declaration, [], home.Home);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? string.Empty);
        home.ModeOf(".ssh").ShouldBe(HomeFileModes.OwnerOnlyDirectory);
        home.Installed(Config).ShouldBe("Include example.conf\n");
    }

    [UnixFact]
    public async Task A_host_that_is_no_longer_declared_loses_its_block_and_its_pins()
    {
        // Arrange
        using HomeScenario home = new();
        _ = await StepRun.Apply(new SshClientStep(Declaration, [TrialSshHost.Create()], home.Home));

        // Act
        _ = await StepRun.Apply(new SshClientStep(Declaration, [], home.Home));

        // Assert
        home.Installed(Pins).ShouldBe(SshClientText.Header);
        home.Installed(Fragment).ShouldBe(SshClientText.Header);
    }

    [Fact(Skip = "ssh is not installed.", SkipUnless = nameof(HasSsh))]
    public async Task The_real_client_reads_the_settings_of_the_fragment()
    {
        // Arrange
        using HomeScenario home = new();
        _ = await StepRun.Apply(new SshClientStep(Declaration, [TrialSshHost.Create()], home.Home));
        ProcessStartInfo start = new(Ssh, ["-G", "-F", home.PathOf(Fragment), "trial"]);

        // Act
        var settings = await new BoundedProcessRunner(TimeSpan.FromSeconds(30)).Run(start, null, TestContext.Current.CancellationToken);

        // Assert
        settings.ExitCode.ShouldBe(0, settings.StandardError);
        var lines = settings.StandardOutput.Split('\n');
        string[] expected =
        [
            "hostname fixture.example.invalid", "user example", "port 2222", "stricthostkeychecking true", "identitiesonly yes", "checkhostip no",
            "hostkeyalias trial-key", "identityfile ~/.ssh/id_example", "serveraliveinterval 30", "serveralivecountmax 3",
            "globalknownhostsfile /dev/null", "verifyhostkeydns false",
        ];
        expected.ShouldAllSatisfy(setting => lines.ShouldContain(setting));
    }

    [UnixFact]
    public async Task A_group_that_can_write_to_the_directory_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(Config, string.Empty);
        File.SetUnixFileMode(home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var observation = await StepRun.Plan(new SshClientStep(Declaration, [TrialSshHost.Create()], home.Home));

        // Assert
        observation.Reason!.ShouldContain("no other account may write to it", StringComparison.Ordinal);
        observation.Reason!.ShouldNotContain("fixture", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(Pins)]
    [InlineData(Fragment)]
    public async Task A_file_that_the_step_did_not_write_is_not_replaced(string name)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled(name, "synthetic private content\n");
        File.SetUnixFileMode(home.PathOf(".ssh"), HomeFileModes.OwnerOnlyDirectory);

        // Act
        var report = await StepRun.Apply(new SshClientStep(Declaration, [TrialSshHost.Create()], home.Home));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe($"{name} was not written by this step, so it is not replaced. Move it away, or declare another name.");
        home.Installed(name).ShouldBe("synthetic private content\n");
    }

    [UnixFact]
    public async Task A_second_name_that_an_interrupted_run_left_is_removed()
    {
        // Arrange
        using HomeScenario home = new();
        SshClientStep step = new(Declaration, [TrialSshHost.Create()], home.Home);
        _ = await StepRun.Apply(step);
        var leftover = home.PathOf($".ssh/.example_hosts.{Guid.NewGuid():N}.tmp");
        File.CreateHardLink(leftover, home.PathOf(Pins));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? string.Empty);
        report.Steps[0].Observed.Descriptions().ShouldBe([$"remove a leftover name of {Pins}"]);
        File.Exists(leftover).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Include example.conf", "Include example.conf")]
    [InlineData("Include example.conf\r\nHost a\r\n", "Include example.conf\r\nHost a\r\n")]
    [InlineData("Host a\nInclude example.conf\n", "Include example.conf\nHost a\nInclude example.conf\n")]
    [InlineData("Include example.conf.old\n", "Include example.conf\nInclude example.conf.old\n")]
    public void The_include_is_added_unless_it_is_the_first_line(string installed, string expected)
    {
        // Act
        var text = SshClientText.Including(System.Text.Encoding.UTF8.GetBytes(installed), "example.conf");

        // Assert
        System.Text.Encoding.UTF8.GetString(text.Span).ShouldBe(expected);
    }

}
