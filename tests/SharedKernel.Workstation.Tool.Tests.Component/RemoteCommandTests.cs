using System.Runtime.Versioning;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests <c>workstation remote</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Remote")]
[UnsupportedOSPlatform("windows")]
public sealed class RemoteCommandTests
{
    [UnixFact]
    public async Task The_commands_report_a_new_machine_set_it_up_and_then_find_nothing_to_change()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();

        // Act
        var before = await scenario.Run("plan");
        var apply = await scenario.Run("apply");
        var after = await scenario.Run("plan");

        // Assert
        before.ExitCode.ShouldBe(ToolExitCodes.Failed, before.Error);
        before.Output.ShouldContain("remote-files: would put the 6 files of commit ", StringComparison.Ordinal);
        before.Output.ShouldContain("remote-files: new: global.json\n", StringComparison.Ordinal);
        apply.ExitCode.ShouldBe(ToolExitCodes.Success, apply.Error);
        after.ShouldSucceed();
        after.Output.ShouldBe(
            "remote-files: nothing to change\nremote-dotnet: nothing to change\nremote-tools: nothing to change\nremote-settings: nothing to change\n");
    }

    [UnixFact]
    public async Task Settings_that_differ_exit_1_and_their_control_characters_are_escaped()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        await scenario.Commit("workstation", "#!/bin/sh\nprintf 'home-files: \\033[2J\\n'\nexit 1\n");
        _ = await scenario.Run("apply");

        // Act
        var run = await scenario.Run("apply");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Output.ShouldContain("remote-settings: home-files: ", StringComparison.Ordinal);
        run.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
        run.Error.ShouldContain("Run workstation converge apply on the machine.", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_machine_that_does_not_answer_exits_2()
    {
        // Arrange
        using var scenario = await RemoteScenario.Create();
        scenario.GoOffline();

        // Act
        var run = await scenario.Run("plan");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("remote-files: The SSH connection to example-box failed with exit code 255. ssh: no route\n", StringComparison.Ordinal);
    }
}
