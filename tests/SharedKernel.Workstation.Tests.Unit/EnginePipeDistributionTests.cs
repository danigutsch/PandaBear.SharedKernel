using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what the script of <see cref="EnginePipeDistribution"/> does with <c>authorized_keys</c>, in the shell of this host.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class EnginePipeDistributionTests
{
    private const UnixFileMode GroupReadable = HomeFileModes.OwnerOnly | UnixFileMode.GroupRead;

    private static readonly string Key = SshKeys.Ed25519(1);
    private static readonly string Other = $"ssh-ed25519 {SshKeys.Ed25519(9)} someone@example.invalid";

    [LinuxFact]
    public async Task A_new_file_and_its_directory_are_private()
    {
        // Arrange
        using EnginePipeScenario scenario = new();

        // Act
        await scenario.Distribution().Authorize(Key, TestContext.Current.CancellationToken);

        // Assert
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(EnginePipeScenario.Line);
        scenario.Linux.ModeOf(EnginePipeScenario.AuthorizedKeys).ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Linux.ModeOf(".ssh").ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData("\n")]
    public async Task Other_lines_and_the_permissions_stay(string end)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        var others = $"# a comment\n\n{Other}\n  # ssh-ed25519 AAAA {EnginePipeDistribution.Comment}\nrestrict {Other}\u00e9";
        _ = scenario.Authorizes(others + end, GroupReadable);

        // Act
        await scenario.Distribution().Authorize(Key, TestContext.Current.CancellationToken);

        // Assert
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe($"{others}\n{EnginePipeScenario.Line}");
        scenario.Linux.ModeOf(EnginePipeScenario.AuthorizedKeys).ShouldBe(GroupReadable);
        Directory.GetFiles(scenario.Linux.PathOf(".ssh")).ShouldHaveSingleItem();
    }

    [LinuxFact]
    public async Task A_former_key_and_a_line_with_other_options_are_replaced_once()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = scenario.Authorizes($"{EnginePipeScenario.LineOf(2)}{Other}\nssh-ed25519 {Key} {EnginePipeDistribution.Comment}\n");

        // Act
        var before = await scenario.Distribution().IsAuthorized(Key, TestContext.Current.CancellationToken);
        await scenario.Distribution().Authorize(Key, TestContext.Current.CancellationToken);
        await scenario.Distribution().Authorize(Key, TestContext.Current.CancellationToken);
        var after = await scenario.Distribution().IsAuthorized(Key, TestContext.Current.CancellationToken);

        // Assert
        (before, after).ShouldBe((false, true));
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe($"{Other}\n{EnginePipeScenario.Line}");
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task The_same_key_in_another_line_is_refused(string mode)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        var text = $"ssh-ed25519 {Key} someone@example.invalid\n{EnginePipeScenario.Line}";
        _ = scenario.Authorizes(text);

        // Act
        var exception = await Record.ExceptionAsync(async () => await scenario.RunScript(mode, Key));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldContain("has the key of the pipe in another line", StringComparison.Ordinal);
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(text);
    }

    [LinuxTheory]
    [InlineData("", "The home directory")]
    [InlineData(".ssh", ".ssh")]
    [InlineData(EnginePipeScenario.AuthorizedKeys, ".ssh/authorized_keys")]
    public async Task What_other_accounts_can_write_to_is_refused(string path, string name)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = scenario.Authorizes(Other);
        File.SetUnixFileMode(scenario.Linux.PathOf(path), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.GroupWrite);

        // Act
        var exception = await Record.ExceptionAsync(async () => await scenario.RunScript("apply", Key));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldContain($"Other accounts can write to {name}.", StringComparison.Ordinal);
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(Other);
    }

    [LinuxTheory]
    [InlineData(".ssh")]
    [InlineData(EnginePipeScenario.AuthorizedKeys)]
    public async Task A_link_is_refused_and_its_target_stays(string path)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        _ = scenario.Authorizes(Other);
        var target = scenario.Linux.PathOf("target");
        Directory.Move(scenario.Linux.PathOf(path), target);
        File.CreateSymbolicLink(scenario.Linux.PathOf(path), target);

        // Act
        var exception = await Record.ExceptionAsync(async () => await scenario.RunScript("apply", Key));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldEndWith($"{path} is a link.", StringComparison.Ordinal);
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(Other);
    }

    [LinuxFact]
    public async Task A_text_that_is_not_a_key_is_never_run()
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        var marker = scenario.Linux.PathOf("ran");

        // Act
        var exception = await Record.ExceptionAsync(async () => await scenario.RunScript("apply", $"$(touch {marker})"));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldEndWith("The key is not valid.", StringComparison.Ordinal);
        marker.ShouldNotExistAsFile();
    }

    [LinuxFact]
    public async Task The_step_for_authorized_keys_and_the_pipe_keep_the_lines_of_each_other()
    {
        // Arrange
        using AuthorizedKeysScenario keys = new();
        using EnginePipeScenario scenario = new(keys.Home);
        _ = keys.WithInstalled(Other + "\n");

        // Act
        await scenario.Distribution().Authorize(Key, TestContext.Current.CancellationToken);
        _ = await StepRun.Apply(keys.Step(3));
        await scenario.Distribution().Authorize(SshKeys.Ed25519(2), TestContext.Current.CancellationToken);
        _ = await StepRun.Apply(keys.Step(4));

        // Assert
        keys.Published.ShouldBe($"{Other}\n{AuthorizedKeysScenario.Managed(4)}{EnginePipeScenario.LineOf(2)}");
        await StepRun.ShouldBeSatisfied(keys.Step(4));
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_success_without_the_final_word_of_the_script_is_a_failure(string mode)
    {
        // Arrange
        using EnginePipeScenario scenario = new() { DropsScript = true };

        // Act
        var exception = await Record.ExceptionAsync(async () => await scenario.RunScript(mode, Key));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldEndWith("did not run to its end.", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("HUP")]
    [InlineData("INT")]
    [InlineData("TERM")]
    public async Task A_script_that_a_signal_ends_leaves_no_other_file(string signal)
    {
        // Arrange
        using EnginePipeScenario scenario = new() { EndingSignal = signal };
        _ = scenario.Authorizes(Other);

        // Act
        var exception = await Record.ExceptionAsync(async () => await scenario.RunScript("apply", Key));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>();
        Directory.GetFiles(scenario.Linux.PathOf(".ssh")).ShouldBe([scenario.Linux.PathOf(EnginePipeScenario.AuthorizedKeys)]);
        scenario.Linux.Installed(EnginePipeScenario.AuthorizedKeys).ShouldBe(Other);
    }
}
