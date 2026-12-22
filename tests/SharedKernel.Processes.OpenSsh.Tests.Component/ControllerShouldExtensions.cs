using SharedKernel.Testing;

namespace SharedKernel.Processes.OpenSsh.Tests.Component;

/// <summary>Names what the pinned SSH tests expect of the controller process runner.</summary>
internal static class ControllerShouldExtensions
{
    /// <summary>Asserts that the controller started no process.</summary>
    /// <param name="controller">The scripted controller runner.</param>
    public static void ShouldNotHaveStartedAnyProcess(this ScriptedProcessRunner controller) => controller.Runs.ShouldBeEmpty();
}
