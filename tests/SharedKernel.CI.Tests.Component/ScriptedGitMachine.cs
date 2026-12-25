using SharedKernel.Processes;

namespace SharedKernel.CI.Tests.Component;

/// <summary>Creates a CI machine whose Git runs answer from a script, without starting a process.</summary>
internal static class ScriptedGitMachine
{
    /// <summary>Returns a machine that answers the first Git run with the first of <paramref name="outputs"/>, the second run with the second, and so on.</summary>
    public static CiMachine InOrder(params ProcessOutput[] outputs) =>
        new(ScriptedProcessRunner.InOrder(outputs), new ExecutableMap(static command => command), TimeProvider.System);
}
