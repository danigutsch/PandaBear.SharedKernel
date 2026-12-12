using System.Formats.Tar;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Produces synthetic test tar files with a prescribed member list.</summary>
internal static class RecoveryTar
{
    /// <summary>Writes the specified members to a new tar file.</summary>
    internal static void Write(string path, params TarEntry[] entries)
    {
        using var file = File.Create(path);
        using var writer = new TarWriter(file);
        foreach (var entry in entries)
        {
            writer.WriteEntry(entry);
        }
    }
}
