using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Secrets;

/// <summary>Keeps each rename relative to the checked directory; Windows pins its directory chain against renames.</summary>
internal sealed partial class MoveDirectory : IDisposable
{
    private readonly List<SafeFileHandle> handles = [];
    private readonly string directory;

    private MoveDirectory(string root, string relative)
    {
        directory = root;
        try
        {
            OpenDirectory(root);
            foreach (string segment in relative.Split('/')[..^1])
            {
                RequireSpelling(segment);
                directory = Path.Join(directory, segment);
                OpenDirectory(OperatingSystem.IsWindows() ? directory : segment);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Opens the parent of an already checked relative file, without following a directory link.</summary>
    public static MoveDirectory Open(string root, string relative) => new(root, relative);

    /// <summary>Rejects case aliases that would evaluate a policy against a different repository path.</summary>
    /// <exception cref="InvalidOperationException">The component spelling is absent.</exception>
    public void RequireSpelling(string name)
    {
        if (!Directory.EnumerateFileSystemEntries(directory).Any(path => string.Equals(Path.GetFileName(path), name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Use the existing spelling of each repository path component.");
        }
    }

    /// <summary>Opens only a nonempty, seekable data file; nonblocking opens keep special Unix files from waiting.</summary>
    /// <exception cref="IOException">The source is unavailable or empty.</exception>
    public FileStream OpenFile(string name)
    {
        SafeFileHandle handle;
        if (OperatingSystem.IsWindows())
        {
            handle = MoveNative.OpenWindows(Path.Join(directory, name), directory: false);
        }
        else
        {
            handle = MoveNative.OpenUnix(Descriptor, name, directory: false);
        }

        try
        {
            if (RandomAccess.GetLength(handle) <= 0)
            {
                throw new IOException("The source must be a nonempty data file.");
            }

            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>Captures the named source, verifies that capture, then publishes or restores it exclusively.</summary>
    /// <exception cref="InvalidOperationException">Another file occupied the source during rollback.</exception>
    public async Task RenameChecked(string source, MoveDirectory target, string destination, Func<string, Task> validate)
    {
        await Capture(source, async pending =>
        {
            await validate(pending).ConfigureAwait(false);
            Rename(pending, target, destination);
        }).ConfigureAwait(false);
    }

    private async Task Capture(string source, Func<string, Task> publish)
    {
        string name = Path.GetFileName(source);
        string pending = name + ".moving";
        try
        {
            Rename(name, this, pending);
        }
        catch (IOException error)
        {
            throw new InvalidOperationException($"The source could not be reserved. Check {source} and {source}.moving before retrying.", error);
        }

        try
        {
            await publish(pending).ConfigureAwait(false);
        }
        catch
        {
            try
            {
                Rename(pending, this, name);
            }
            catch (IOException error)
            {
                throw new InvalidOperationException($"The source could not be put back. Inspect {source}.moving before retrying.", error);
            }

            throw;
        }
    }

    /// <summary>Renames one entry without overwriting an existing destination or copying across file systems.</summary>
    /// <exception cref="IOException">The native filesystem refused the exclusive rename.</exception>
    private void Rename(string name, MoveDirectory target, string newName)
    {
        bool moved;
        if (OperatingSystem.IsWindows())
        {
            moved = MoveNative.MoveWindows(Path.Join(directory, name), Path.Join(target.directory, newName), 0);
        }
        else if (OperatingSystem.IsMacOS())
        {
            moved = MoveNative.RenameMac(Descriptor, name, target.Descriptor, newName, 4) == 0; // WHY: 4 is RENAME_EXCL.
        }
        else
        {
            moved = Libc.renameat2(Descriptor, name, target.Descriptor, newName, 1) == 0; // WHY: 1 is RENAME_NOREPLACE.
        }

        GC.KeepAlive(this);
        GC.KeepAlive(target);
        if (!moved)
        {
            throw new IOException("Exclusive rename failed. Check that the destination is free and on the same filesystem.");
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var handle in handles)
        {
            handle.Dispose();
        }
    }

    private int Descriptor => handles.Count == 0
        ? (OperatingSystem.IsMacOS() ? -2 : Libc.AT_FDCWD)
        : handles[^1].DangerousGetHandle().ToInt32();

    private void OpenDirectory(string name) =>
        handles.Add(OperatingSystem.IsWindows() ? MoveNative.OpenWindows(name, directory: true) : MoveNative.OpenUnix(Descriptor, name, directory: true));
}
