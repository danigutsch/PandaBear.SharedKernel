using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A repository with sources and a home directory of its own, both temporary.</summary>
internal sealed class HomeScenario : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates an empty repository and an empty home directory.</summary>
    public HomeScenario()
    {
        Assets = Directory.CreateDirectory(Path.Join(_directory.Path, "assets")).FullName;
        Home = Directory.CreateDirectory(Path.Join(_directory.Path, "home")).FullName;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Home, HomeFileModes.OwnerOnlyDirectory);
        }
    }

    /// <summary>Gets the directory of the sources.</summary>
    public string Assets { get; }

    /// <summary>Gets the home directory.</summary>
    public string Home { get; }

    /// <summary>Gets or sets the runtime directory of the account.</summary>
    public string? RuntimeDirectory { get; set; }

    /// <summary>Gets or sets the declared private files.</summary>
    public PrivateFilesDeclaration? PrivateFiles { get; set; }

    /// <summary>Writes a source.</summary>
    public HomeScenario WithSource(string name, string content)
    {
        Write(Path.Join(Assets, name), content);
        return this;
    }

    /// <summary>Writes a file of the home directory.</summary>
    public HomeScenario WithInstalled(string name, string content)
    {
        Write(PathOf(name), content);
        return this;
    }

    /// <summary>Writes a file of the home directory with permissions.</summary>
    [UnsupportedOSPlatform("windows")]
    public HomeScenario WithInstalled(string name, string content, UnixFileMode mode)
    {
        WithInstalled(name, content);
        File.SetUnixFileMode(PathOf(name), mode);
        return this;
    }

    /// <summary>Writes a program into the home directory and returns its path.</summary>
    /// <param name="name">The name.</param>
    /// <param name="body">The shell script.</param>
    [UnsupportedOSPlatform("windows")]
    public string Program(string name, string body)
    {
        FakeExecutable.WriteScript(PathOf(name), body);
        return PathOf(name);
    }

    /// <summary>Returns the path of an entry of the home directory.</summary>
    public string PathOf(string name) => Path.Join(Home, name);

    /// <summary>Returns the content of a file of the home directory.</summary>
    public string Installed(string name) => File.ReadAllText(PathOf(name));

    /// <summary>Returns the permissions of an entry of the home directory.</summary>
    [UnsupportedOSPlatform("windows")]
    public UnixFileMode ModeOf(string name) => File.GetUnixFileMode(PathOf(name));

    /// <summary>Creates the step for files.</summary>
    public HomeFilesStep Step(params HomeFile[] files) => Step(new HomeFilesDeclaration(files));

    /// <summary>Creates the step.</summary>
    public HomeFilesStep Step(HomeFilesDeclaration declaration, IReadOnlyDictionary<string, IHomeFileKind>? kinds = null) =>
        new(declaration, Assets, Home, kinds, RuntimeDirectory, PrivateFiles);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
