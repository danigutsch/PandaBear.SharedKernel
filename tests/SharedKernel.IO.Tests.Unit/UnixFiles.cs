using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Creates files with exact Unix permissions.</summary>
[UnsupportedOSPlatform("windows")]
internal static class UnixFiles
{
    /// <summary>Writes synthetic text to a new file with exactly <paramref name="mode"/>, whatever the umask, and returns its path.</summary>
    public static string Create(string directory, string name, UnixFileMode mode)
    {
        var path = Path.Join(directory, name);
        File.WriteAllText(path, "synthetic input");
        File.SetUnixFileMode(path, mode);
        return path;
    }
}
