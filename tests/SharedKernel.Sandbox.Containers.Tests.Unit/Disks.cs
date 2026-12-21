using SharedKernel.Testing;

namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>A workspace and a home directory on a disk, with a watch over them.</summary>
internal sealed class Disks : IDisposable
{
    /// <summary>The disk of the containers.</summary>
    public const string Storage = "/storage";

    private readonly TemporaryDirectory _directory = new();
    private readonly List<string> _locked = [];

    /// <summary>Creates the directories.</summary>
    public Disks()
    {
        Workspace = Directory.CreateDirectory(Path.Join(_directory.Path, "work")).FullName;
        Home = Directory.CreateDirectory(Path.Join(_directory.Path, "home")).FullName;
        Outside = Directory.CreateDirectory(Path.Join(_directory.Path, "outside")).FullName;
    }

    /// <summary>Gets the workspace.</summary>
    public string Workspace { get; }

    /// <summary>Gets the home directory.</summary>
    public string Home { get; }

    /// <summary>Gets a directory that the command does not use.</summary>
    public string Outside { get; }

    /// <summary>Writes a file of a length.</summary>
    public static void Write(string path, int length) => File.WriteAllBytes(path, new byte[length]);

    /// <summary>Creates a directory in the workspace with a file of a length, which this process cannot read until disposal.</summary>
    public void Lock(string name, int length)
    {
        var directory = Directory.CreateDirectory(Path.Join(Workspace, name)).FullName;
        Write(Path.Join(directory, "file"), length);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(directory, UnixFileMode.None);
            _locked.Add(directory);
        }
    }

    /// <summary>Returns a watch over the workspace and home directory, and the disks of both and of <see cref="Storage"/>.</summary>
    public DiskWatch Watch(SandboxLimits limits, Func<string, long>? freeBytes = null) =>
        new([Workspace, Home], [Workspace, Home, Storage], limits, freeBytes ?? (static _ => long.MaxValue));

    /// <inheritdoc />
    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (var directory in _locked)
            {
                File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        _directory.Dispose();
    }
}
