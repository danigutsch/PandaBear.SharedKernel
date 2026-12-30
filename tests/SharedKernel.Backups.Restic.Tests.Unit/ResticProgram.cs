namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Finds the real restic for Windows in the absolute directories of <c>PATH</c>.</summary>
internal static class ResticProgram
{
    /// <summary>The skip reason of a test that needs the real program on Windows.</summary>
    public const string UnavailableReason = "The host is not Windows, or restic is not installed.";

    /// <summary>Gets whether the host is Windows and has the program.</summary>
    public static bool IsAvailable => PlatformProbes.IsWindows && HostCapabilities.Require("restic", Find() is not null, UnavailableReason);

    /// <summary>Returns the absolute path of the program, or <see langword="null"/>.</summary>
    public static string? Find() => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Where(Path.IsPathFullyQualified)
        .Select(static directory => Path.Join(directory, "restic.exe"))
        .FirstOrDefault(File.Exists);
}
