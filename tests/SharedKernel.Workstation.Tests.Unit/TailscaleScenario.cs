namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A Windows host with Tailscale.</summary>
internal static class TailscaleScenario
{
    /// <summary>Creates the step for a host whose Tailscale command answers the given arguments.</summary>
    public static TailscaleStep Step(Func<string, ProcessOutput> answer) => new(
        new TailscaleDeclaration(true),
        "tailscale.exe",
        new ScriptedProcessRunner((startInfo, _, _) => Task.FromResult(answer(string.Join(' ', startInfo.ArgumentList)))));
}
