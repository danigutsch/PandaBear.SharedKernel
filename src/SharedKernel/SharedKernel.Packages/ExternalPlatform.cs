using System.Runtime.InteropServices;

namespace SharedKernel.Packages;

/// <summary>The platforms that an external asset can be restricted to.</summary>
internal static class ExternalPlatform
{
    /// <summary>Gets every platform that a configuration can name.</summary>
    public static IReadOnlyList<string> Ids { get; } = ["linux-x64", "linux-arm64", "osx-x64", "osx-arm64", "win-x64", "win-arm64"];

    /// <summary>Gets the platform of this host, which is not one of <see cref="Ids"/> on another system or architecture.</summary>
    public static string Current { get; } = $"{OperatingSystemId()}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";

    private static string OperatingSystemId()
    {
        if (OperatingSystem.IsWindows())
        {
            return "win";
        }

        if (OperatingSystem.IsMacOS())
        {
            return "osx";
        }

        return OperatingSystem.IsLinux() ? "linux" : "other";
    }
}
