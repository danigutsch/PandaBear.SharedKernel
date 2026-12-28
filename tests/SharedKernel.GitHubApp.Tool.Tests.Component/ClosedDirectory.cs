using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Takes every permission from a directory until it is disposed, so that nothing below it can be looked up.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ClosedDirectory : IDisposable
{
    private readonly string _path;
    private readonly UnixFileMode _mode;

    /// <summary>Closes <paramref name="path"/>.</summary>
    public ClosedDirectory(string path)
    {
        _path = path;
        _mode = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
    }

    /// <summary>Gives the directory its mode back.</summary>
    public void Dispose() => File.SetUnixFileMode(_path, _mode);
}
