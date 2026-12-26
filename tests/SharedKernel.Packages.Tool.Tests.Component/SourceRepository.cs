using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>A repository that declares an apt repository, a Nix release, and a Homebrew account, with the key file and the archive in it.</summary>
[SupportedOSPlatform("linux")]
internal sealed class SourceRepository : IDisposable
{
    /// <summary>The path of the settings.</summary>
    public const string Settings = ".config/sharedkernel-packages.json";

    /// <summary>The path of the key file.</summary>
    public const string Key = "files/vendor.asc";

    /// <summary>The path of the Nix archive.</summary>
    public const string Archive = "files/nix-1.2.3-x86_64-linux.tar.xz";

    private const string Digest = "1111111111111111111111111111111111111111111111111111111111111111";

    private const string Declaration =
        $$"""
        {"version":1,"packages":{"apt":["git"]},"minimumReleaseAgeDays":7,"brew":{"serviceOwner":"example-service"},
        "sources":{"apt":[{"name":"vendor","keyFile":"{{Key}}","keySha256":"{{Digest}}","uri":"https://packages.example.com/apt","suite":"stable","components":["main"],"architectures":["amd64"]}]},
        "nix":{"release":"1.2.3","archiveSha256":"{{Digest}}","installerSha256":"{{Digest}}","archiveDirectory":"files"} }
        """;

    private readonly TemporaryDirectory _directory = PackagesToolHarness.CreateRepository(Declaration);

    /// <summary>Writes the files, which only the account can change.</summary>
    public SourceRepository()
    {
        const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        Directory.CreateDirectory(PathOf("files"), ownerOnly | UnixFileMode.UserExecute);
        foreach (var file in new[] { Key, Archive })
        {
            File.WriteAllText(PathOf(file), "synthetic");
            File.SetUnixFileMode(PathOf(file), ownerOnly);
        }
    }

    /// <summary>Gets the root.</summary>
    public string Root => _directory.Path;

    /// <summary>Gets what every command starts its programs with. It fails on any program.</summary>
    public ScriptedProcessRunner Runner { get; } = ScriptedProcessRunner.InOrder();

    /// <summary>Returns the refusal of a place that another account can change.</summary>
    public static string Refusal(string place) =>
        $"This command can run programs through sudo, so {(place == "." ? "the root of the repository" : place)} must belong to the running account or root, "
        + "and neither its group nor others may write to it.\n";

    /// <summary>Returns the absolute path of a name in the repository.</summary>
    public string PathOf(string path) => Path.Combine(_directory.Path, path);

    /// <summary>Lets the group change a file or a directory.</summary>
    public void AllowGroup(string place) => File.SetUnixFileMode(PathOf(place), File.GetUnixFileMode(PathOf(place)) | UnixFileMode.GroupWrite);

    /// <summary>Runs a command line, whose words are separated by spaces.</summary>
    public async Task<(int ExitCode, string Output, string Error)> Run(string? command) => await PackagesToolHarness.RunOn(
        Root, new PackageHost(new ExecutableMap(PackagesToolHarness.ResolveAll), Runner, Runner, Root), command?.Split(' ') ?? []);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
