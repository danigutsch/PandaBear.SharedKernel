using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Keeps files private with Unix owners and permissions: 0700 for directories and 0600 for files.</summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxEngineFileAccess : EngineFileAccess
{
    private const UnixFileMode EnteredByOthers = UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <inheritdoc />
    public override bool CheckAncestor(string path, bool isEnclosed)
    {
        var status = UnixFileStatus.ReadPath(path);
        if (status.Type != UnixFileType.Directory || !status.IsOwnedByCurrentUser || (!isEnclosed && (status.SharedMode & HomeFileModes.WritableByOthers) != 0))
        {
            throw new InvalidOperationException($"{path} must be a directory of the account that no other account can change.");
        }

        return isEnclosed || (status.Mode & EnteredByOthers) == 0;
    }

    /// <inheritdoc />
    public override void CreateDirectory(string path)
    {
        Directory.CreateDirectory(path, HomeFileModes.OwnerOnlyDirectory);
        var status = UnixFileStatus.ReadPath(path);
        if (status.Type != UnixFileType.Directory || !status.IsOwnedByCurrentUser || status.Mode != HomeFileModes.OwnerOnlyDirectory)
        {
            throw NotPrivate(path);
        }
    }

    /// <inheritdoc />
    public override FileStream OpenPrivate(string path, FileMode mode)
    {
        // WHY: Opening follows a link and can wait at a named pipe, so the name itself is checked first.
        if (mode != FileMode.CreateNew && InstalledFile.Status(path) is { } named)
        {
            Require(path, named);
        }

        FileStreamOptions options = new() { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = 0 };
        if (mode != FileMode.Open)
        {
            options.UnixCreateMode = HomeFileModes.OwnerOnly;
        }

        return Checked(path, new FileStream(path, options));
    }

    private static FileStream Checked(string path, FileStream stream)
    {
        try
        {
            Require(path, UnixFileStatus.Read(stream.SafeFileHandle));
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static void Require(string path, UnixFileStatus status)
    {
        if (status.Type != UnixFileType.RegularFile || !status.IsOwnedByCurrentUser || status.LinkCount != 1 || status.Mode != HomeFileModes.OwnerOnly)
        {
            throw NotPrivate(path);
        }
    }
}
