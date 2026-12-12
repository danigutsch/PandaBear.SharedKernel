namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tells tests where a memory-backed file system and a disk are.</summary>
internal static class MemoryFileSystem
{
    /// <summary>Gets the test output directory.</summary>
    public static string Disk => AppContext.BaseDirectory.TrimEnd('/');
}
