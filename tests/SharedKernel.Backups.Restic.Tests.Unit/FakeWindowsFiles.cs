using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Files in memory, with trusted access rules unless a test says otherwise.</summary>
internal sealed class FakeWindowsFiles : IWindowsFiles
{
    /// <summary>Gets the installed files by path.</summary>
    public Dictionary<string, byte[]> Installed { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the private files by path.</summary>
    public Dictionary<string, string> Private { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the paths of the published files in their order.</summary>
    public List<string> Published { get; } = [];

    /// <summary>Gets or sets whether another account can change the directory.</summary>
    public bool IsOpenToOthers { get; set; }

    /// <summary>Gets or sets whether a published file is lost.</summary>
    public bool LosesFiles { get; set; }

    /// <summary>Gets or sets whether the directory to back up is on a network drive.</summary>
    public bool IsNetworkDrive { get; set; }

    /// <summary>Gets or sets what else a check of an installed file does.</summary>
    public Action? OnCheck { get; set; }

    /// <summary>Gets or sets what else a publication does.</summary>
    public Action? OnPublish { get; set; }

    /// <inheritdoc />
    public Task<bool> IsInstalled(ApprovedFile file, CancellationToken cancellationToken)
    {
        OnCheck?.Invoke();
        return IsOpenToOthers
            ? throw new InvalidOperationException("another account may change the directory")
            : Task.FromResult(Installed.TryGetValue(file.Path, out var content) && Convert.ToHexString(SHA256.HashData(content)) == file.Sha256);
    }

    /// <inheritdoc />
    public void Publish(ApprovedFile file, ReadOnlySpan<byte> content)
    {
        Published.Add(file.Path);
        OnPublish?.Invoke();
        if (!LosesFiles)
        {
            Installed[file.Path] = content.ToArray();
        }
    }

    /// <inheritdoc />
    public async Task<Stream> Hold(ApprovedFile file, CancellationToken cancellationToken) => await IsInstalled(file, cancellationToken)
        ? new MemoryStream(Installed[file.Path], writable: false)
        : throw new InvalidOperationException("not the approved file");

    /// <summary>Gets or sets the path that another account can replace.</summary>
    public string? ReplaceablePath { get; set; }

    /// <summary>Gets the prepared directories.</summary>
    public List<string> Prepared { get; } = [];

    /// <inheritdoc />
    public void RequireProtected(string path)
    {
        if (path == ReplaceablePath)
        {
            throw new InvalidOperationException("another account can replace the file");
        }
    }

    /// <inheritdoc />
    public void PreparePrivateDirectory(string path)
    {
        RequireProtected(path);
        Prepared.Add(path);
    }

    /// <inheritdoc />
    public Stream OpenPrivate(string path) => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Private[path]), writable: false);

    /// <summary>Gets the report files by path.</summary>
    public Dictionary<string, MemoryStream> Reports { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the pruned directories with their pattern and how many files they keep.</summary>
    public List<(string Directory, string Pattern, int Keep)> Pruned { get; } = [];

    /// <summary>Returns the text of a report file.</summary>
    public string Report(string path) => System.Text.Encoding.UTF8.GetString(Reports[path].ToArray());

    /// <inheritdoc />
    public Stream CreateReport(string path)
    {
        RequireProtected(path);
        return Reports[path] = new MemoryStream();
    }

    /// <inheritdoc />
    public void Prune(string directory, string pattern, int keep)
    {
        RequireProtected(directory);
        Pruned.Add((directory, pattern, keep));
    }

    /// <inheritdoc />
    public bool IsOnFixedDrive(string path) => !IsNetworkDrive;
}
