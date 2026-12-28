namespace SharedKernel.Backups.Restic;

/// <summary>The platforms that a backup can be declared for, and the comparison of their paths.</summary>
internal static class BackupPlatform
{
    /// <summary>The platform of <c>sources</c>.</summary>
    public const string Linux = "linux";

    /// <summary>The platform of <c>windowsTask</c>.</summary>
    public const string Windows = "windows";

    /// <summary>The problem of a property with another platform.</summary>
    public const string Problem = "platform must be linux or windows.";

    /// <summary>Reports whether a value is a platform.</summary>
    public static bool IsKnown(string? platform) => platform is Linux or Windows;

    /// <summary>Returns the platform of an absolute path.</summary>
    public static string Of(string path) => path[0] == '/' ? Linux : Windows;

    /// <summary>Returns the segments of a path from the root down, in upper case for Windows, where case makes no difference.</summary>
    /// <param name="platform">The platform.</param>
    /// <param name="path">The absolute path, or on Linux one below <c>~/</c>.</param>
    /// <param name="home">The directory that <c>~</c> stands for.</param>
    /// <exception cref="InvalidOperationException">The home directory is not a Linux path or has characters of a pattern.</exception>
    public static string[] Segments(string platform, string path, string home) => platform == Windows
        ? path.ToUpperInvariant().Split('\\', '/')
        : (SnapshotPath.Archive(BackupRules.ResolveHome(path, home))
            ?? throw new InvalidOperationException("The home directory is not a Linux path, or has characters that restic reads as a pattern."))[1..].Split('/');

    /// <summary>Reports whether a path is a directory or below it.</summary>
    public static bool IsWithin(string[] directory, string[] path) => path.AsSpan().StartsWith(directory);
}
