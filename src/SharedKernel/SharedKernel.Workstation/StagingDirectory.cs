using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>The private runtime directory of the account, where files wait until root copies them.</summary>
[SupportedOSPlatform("linux")]
internal static class StagingDirectory
{
    /// <summary>Returns the runtime directory, which only the account can use, so nobody can exchange a file there before root reads it.</summary>
    /// <exception cref="InvalidOperationException">The directory is not set, or it is not for the account only.</exception>
    /// <exception cref="IOException">The directory cannot be read.</exception>
    public static string Require(string? runtimeDirectory)
    {
        if (runtimeDirectory is null || !Path.IsPathFullyQualified(runtimeDirectory))
        {
            throw new InvalidOperationException("XDG_RUNTIME_DIR must name the private runtime directory of the account, where the files are staged.");
        }

        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runtimeDirectory));
        using var directory = LinuxHeldDirectory.Open(path);
        var status = directory.ReadStatus();
        return status.IsOwnedByCurrentUser && status.Mode == HomeFileModes.OwnerOnlyDirectory
            ? path
            : throw new InvalidOperationException("XDG_RUNTIME_DIR must belong to the account and have the permissions 0700.");
    }
}
