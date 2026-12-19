namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Reports whether the host can run the Unix-program fixtures of the PowerShell bootstrap tests.</summary>
internal static class UnixPowerShellProbe
{
    /// <summary>Gets a value indicating whether the host is not Windows and <c>pwsh</c> is available.</summary>
    public static bool IsAvailable => !OperatingSystem.IsWindows() && PowerShell.IsAvailable;
}
