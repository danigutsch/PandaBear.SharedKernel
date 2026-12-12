using System.Runtime.Versioning;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Owns a new owner-only directory directly under <c>/tmp</c>, whatever <c>TMPDIR</c> names, and deletes it on disposal.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ShortTemporaryDirectory : IDisposable
{
    /// <summary>Creates the directory.</summary>
    public ShortTemporaryDirectory()
    {
        Path = System.IO.Path.Combine("/tmp", "skt-" + System.IO.Path.GetRandomFileName());
        Directory.CreateDirectory(Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Gets the absolute directory path.</summary>
    public string Path { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
