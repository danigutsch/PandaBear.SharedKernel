namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Writes private files to a drive in memory.</summary>
/// <param name="system">The drive.</param>
internal sealed class FakePrivateFiles(FakeWindowsFileSystem system) : IPrivateFiles
{
    /// <summary>Gets the changes in their order.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets or sets what else happens when the lock is taken.</summary>
    public Action? OnLock { get; set; }

    /// <summary>Gets or sets what else happens before the new file is put in place.</summary>
    public Action? OnReplace { get; set; }

    /// <summary>Gets a value indicating whether the lock is held.</summary>
    public bool IsLocked { get; private set; }

    /// <inheritdoc />
    public void CreateDirectory(string path)
    {
        Changes.Add("create " + path);
        system.Directories[path] = FakeWindowsFileSystem.Private;
    }

    /// <inheritdoc />
    public IDisposable Lock(string path)
    {
        Changes.Add("lock " + path);
        OnLock?.Invoke();
        system.Files.TryAdd(path, ([], FakeWindowsFileSystem.Private));
        IsLocked = true;
        return new Held(this);
    }

    /// <inheritdoc />
    public void Create(string path, ReadOnlySpan<byte> content)
    {
        IsLocked.ShouldBeTrue();
        Changes.Add("create " + path);
        system.Files.Add(path, (content.ToArray(), FakeWindowsFileSystem.Private));
    }

    /// <inheritdoc />
    public void Replace(string source, string destination)
    {
        IsLocked.ShouldBeTrue();
        OnReplace?.Invoke();
        Changes.Add("replace " + destination);
        system.Files[destination] = system.Files[source];
        system.Files.Remove(source);
    }

    /// <inheritdoc />
    public void Delete(string path)
    {
        IsLocked.ShouldBeTrue();
        Changes.Add("delete " + path);
        system.Files.Remove(path);
    }

    private sealed class Held(FakePrivateFiles files) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => files.IsLocked = false;
    }
}
