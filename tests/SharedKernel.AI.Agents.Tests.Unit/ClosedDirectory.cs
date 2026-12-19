using System.Runtime.Versioning;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A directory that cannot be read until this is disposed.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ClosedDirectory : IDisposable
{
    private readonly string _path;

    /// <summary>Closes the directory.</summary>
    internal ClosedDirectory(string path)
    {
        _path = path;
        File.SetUnixFileMode(path, UnixFileMode.None);
    }

    /// <inheritdoc />
    public void Dispose() => File.SetUnixFileMode(_path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}
