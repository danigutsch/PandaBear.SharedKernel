using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that a setup command starts only a program that no other account can change.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[UnsupportedOSPlatform("windows")]
public sealed class SetupCommandTrustTests
{
    private const UnixFileMode Account = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Gets whether the account is not root and <c>/bin</c> is a link, as on a Linux distribution with a merged <c>/usr</c>.</summary>
    public static bool HasLinkedBin => PlatformProbes.IsUnprivilegedUnix && new DirectoryInfo("/bin").LinkTarget is not null;

    [UnixTheory]
    [InlineData(".tool/bin/tool", UnixFileMode.GroupWrite)]
    [InlineData(".tool/bin/tool", UnixFileMode.OtherWrite)]
    [InlineData(".tool/bin", UnixFileMode.GroupWrite)]
    [InlineData(".tool", UnixFileMode.OtherWrite)]
    public async Task A_check_that_others_can_change_is_not_started(string writable, UnixFileMode mode)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.ProvideTool();
        var path = scenario.InHome(writable);
        File.SetUnixFileMode(path, Account | mode);

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.Steps.ShouldBeEmpty();
        report.Remaining.ShouldBeBlocked(
            $"toolchain: ~/.tool/bin/tool is not started: {path} must belong to the running account or root, and neither its group nor others may write to it.");
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task An_installer_that_others_can_change_is_not_started()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        File.SetUnixFileMode(scenario.ToolInstaller, Account | UnixFileMode.OtherWrite);

        // Act
        var report = await scenario.Desktop.Apply();

        // Assert
        report.ShouldHaveFailedStep($"toolchain: ~/.bootstrap/tool-init is not started: {scenario.ToolInstaller} must belong");
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_link_is_followed_and_the_directories_of_its_target_count()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        scenario.ProvideTool();
        var shared = scenario.InHome("shared");
        Directory.CreateDirectory(shared);
        File.Move(scenario.Tool, Path.Combine(shared, "real-tool"));
        File.CreateSymbolicLink(scenario.Tool, "../../shared/real-tool");
        var trusted = await scenario.Desktop.Plan();
        File.SetUnixFileMode(shared, Account | UnixFileMode.GroupWrite);

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        trusted.ShouldBeSettled();
        plan.ShouldBeBlocked($"{shared} must belong");
    }

    [UnixFact]
    public async Task A_link_without_a_target_is_a_missing_program()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        Directory.CreateDirectory(Path.GetDirectoryName(scenario.Tool)!);
        File.CreateSymbolicLink(scenario.Tool, "absent");

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldHavePending(SetupCommandScenario.InstallToolchain);
    }

    [UnixTheory]
    [InlineData("tool", "holds more than 40 links")]
    [InlineData("directory/../other", "leads through a link whose target has '..' after a name")]
    public async Task A_link_that_cannot_be_judged_is_not_followed(string target, string reason)
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        Directory.CreateDirectory(Path.GetDirectoryName(scenario.Tool)!);
        File.CreateSymbolicLink(scenario.Tool, target);

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldBeBlocked($"toolchain: ~/.tool/bin/tool is not started: its path {reason}.");
    }

    [UnixFact]
    public async Task A_directory_is_not_a_program()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithToolchain();
        Directory.CreateDirectory(scenario.Tool);

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldBeBlocked($"{scenario.Tool} is not a regular file.");
    }

    [UnixFact]
    public async Task The_group_may_write_to_the_homebrew_prefix_of_the_account_as_homebrew_sets_it_up()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        scenario.ProvideMachineProgram();
        scenario.Desktop.Host.Formulae.Add("vm");
        scenario.Machines.Add("default");
        File.SetUnixFileMode(scenario.Prefix, Account | UnixFileMode.GroupWrite);
        File.SetUnixFileMode(Path.Combine(scenario.Prefix, "bin"), Account | UnixFileMode.GroupWrite);
        var group = await scenario.Desktop.Plan();
        File.SetUnixFileMode(scenario.Prefix, Account | UnixFileMode.OtherWrite);

        // Act
        var others = await scenario.Desktop.Plan();

        // Assert
        group.ShouldBeSettled();
        others.ShouldBeBlocked($"{scenario.Prefix} must belong");
    }

    [UnixFact]
    public async Task The_group_may_not_write_to_a_prefix_that_homebrew_is_not_used_from()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        scenario.ProvideMachineProgram();
        scenario.Desktop.Host.Owners[scenario.Prefix] = "502";
        File.SetUnixFileMode(scenario.Prefix, Account | UnixFileMode.GroupWrite);

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.Problems.ShouldHaveSingleItem().Message.ShouldContain($"{scenario.Prefix} must belong", StringComparison.Ordinal);
        scenario.Started.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_group_may_not_write_to_a_program_of_the_homebrew_prefix()
    {
        // Arrange
        using var scenario = SetupCommandScenario.WithMachine();
        scenario.ProvideMachineProgram();
        scenario.Desktop.Host.Formulae.Add("vm");
        File.SetUnixFileMode(scenario.Machine, Account | UnixFileMode.GroupWrite);

        // Act
        var plan = await scenario.Desktop.Plan();

        // Assert
        plan.ShouldBeBlocked($"machine: {scenario.Machine} is not started: {scenario.Machine} must belong to the running account, and neither its group nor others may write to it.");
        scenario.Started.ShouldBeEmpty();
    }

    [UnprivilegedUnixFact]
    public void A_program_or_link_of_root_is_trusted_outside_the_homebrew_prefix_only()
    {
        // Arrange
        Action inPrefix = static () => UnixTrustedProgram.Require("/usr/bin/env", "/usr/bin");

        // Act
        var exception = inPrefix.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("must belong to the running account", StringComparison.Ordinal);
        UnixTrustedProgram.Require("/usr/bin/env", homebrewPrefix: null);
    }

    [Fact(SkipType = typeof(SetupCommandTrustTests), SkipUnless = nameof(HasLinkedBin), Skip = "The test needs an account other than root and a host where /bin is a link.")]
    public void A_link_of_root_in_the_homebrew_prefix_is_refused_although_its_target_is_outside()
    {
        // Arrange
        const string directory = "/bin";
        Action inPrefix = static () => UnixTrustedProgram.Require("/bin/env", directory);

        // Act
        var exception = inPrefix.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("/bin must belong to the running account.");
    }

    [UnixTheory]
    [InlineData(UnixFileType.SymbolicLink, 501u, false, false)]
    [InlineData(UnixFileType.SymbolicLink, 0u, false, true)]
    [InlineData(UnixFileType.SymbolicLink, 501u, true, false)]
    [InlineData(UnixFileType.SymbolicLink, 0u, true, false)]
    [InlineData(UnixFileType.RegularFile, 501u, true, false)]
    [InlineData(UnixFileType.RegularFile, 0u, true, false)]
    [InlineData(UnixFileType.Directory, 501u, true, false)]
    [InlineData(UnixFileType.Directory, 0u, true, true)]
    public void What_another_account_owns_is_never_trusted_and_the_prefix_accepts_only_directories_of_root(UnixFileType type, uint owner, bool isInHomebrew, bool expected)
    {
        // Act
        var isTrusted = UnixTrustedProgram.IsTrusted(type, isOwned: false, owner, Account, ownsEntry: true, isInHomebrew);

        // Assert
        isTrusted.ShouldBe(expected);
    }
}
