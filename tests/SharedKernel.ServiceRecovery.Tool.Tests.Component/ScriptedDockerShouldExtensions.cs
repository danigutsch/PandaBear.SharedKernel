namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>States what a test expects the scripted native runtime to have been asked, in the caller's words.</summary>
internal static class ScriptedDockerShouldExtensions
{
    /// <summary>Asserts that no recorded native request stopped a container.</summary>
    public static void ShouldNeverHaveStopped(this ScriptedDocker runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        runtime.Requests.Any(request => request.Arguments.Contains("stop")).ShouldBeFalse("A native request stopped a container.");
    }
}
