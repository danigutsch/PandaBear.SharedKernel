using System.Text;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>A repository that declares a Nix release with synthetic pins, and the fake host that the setup prepares.</summary>
internal sealed class NixScenario : IDisposable
{
    /// <summary>The declared release.</summary>
    public const string Release = "1.2.3";

    /// <summary>The path of the archive below the release host.</summary>
    public const string Archive = "nix/nix-1.2.3/nix-1.2.3-x86_64-linux.tar.xz";

    /// <summary>A configuration that a host had before Nix was installed.</summary>
    public const string Custom = "# local settings\nbuild-users-group = other\nsubstituters = https://cache.example.com/\nexperimental-features = ca-derivations\n";

    /// <summary>The path of the moved configuration with the default state name.</summary>
    public const string Saved = FakeNixHost.Configuration + ".sharedkernel-before-install";

    /// <summary>The configuration that the installer writes when one was saved.</summary>
    public const string InstallerConfiguration = "include " + Saved + "\nbuild-users-group = nixbld\n";

    private static readonly byte[] ArchiveContent = "synthetic archive"u8.ToArray();
    private readonly TemporaryDirectory _repository;
    private readonly TemporaryDirectory _home = new();

    /// <summary>Declares the release with the pins of the synthetic archive, any further <paramref name="members"/>, and the <paramref name="others"/> beside it.</summary>
    public NixScenario(
        string members = """ "experimentalFeatures":["nix-command","flakes"]""",
        string? archiveSha256 = null,
        string? installerSha256 = null,
        string others = """ "packages":{}""")
    {
        var archive = archiveSha256 ?? ExternalSamples.Sha256(ArchiveContent);
        var installer = installerSha256 ?? ExternalSamples.Sha256(Encoding.UTF8.GetBytes(FakeNixHost.Installer));
        var further = members.Length == 0 ? string.Empty : "," + members;
        _repository = ConfigurationRepository.Create(
            $$$"""{"version":1,{{{others}}},"nix":{"release":"{{{Release}}}","archiveSha256":"{{{archive}}}","installerSha256":"{{{installer}}}"{{{further}}}}}""");
        Downloads.Serve(Archive, ArchiveContent);
    }

    /// <summary>Gets the fake host.</summary>
    public FakeNixHost Host { get; } = new();

    /// <summary>Gets the served downloads.</summary>
    public AssetDownloads Downloads { get; } = new();

    /// <summary>Gets or sets the platform of the host.</summary>
    public string Platform { get; set; } = "linux-x64";

    /// <summary>Gets or sets the path of a <c>nix</c> on <c>PATH</c>.</summary>
    public string? NixOnPath { get; set; }

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Creates a scenario whose host runs Nix with <paramref name="configuration"/>.</summary>
    public static NixScenario Installed(string configuration)
    {
        var scenario = new NixScenario();
        scenario.Host.InstallNix();
        scenario.Host.StartDaemon();
        scenario.Host.SetFile(FakeNixHost.Configuration, configuration);
        return scenario;
    }

    /// <summary>Creates a scenario whose installation ended after the installer, before the configuration moved back.</summary>
    public static NixScenario InterruptedAfterInstaller(string saved = Custom)
    {
        var scenario = new NixScenario();
        scenario.Host.InstallNix();
        scenario.Host.SetFile(Saved, saved, "81a0");
        scenario.Host.SetFile(FakeNixHost.Configuration, InstallerConfiguration);
        return scenario;
    }

    /// <summary>Writes a file of the repository.</summary>
    public void WriteRepositoryFile(string path, byte[]? content = null)
    {
        var file = Path.Combine(_repository.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content ?? ArchiveContent);
    }

    /// <summary>Plans the setup without changing anything.</summary>
    public async Task<PackageSetupPlan> Plan()
    {
        var setup = await Setup();
        return await setup.Plan(TestContext.Current.CancellationToken);
    }

    /// <summary>Applies the setup.</summary>
    public async Task<PackageSetupReport> Apply(bool allowElevation = true)
    {
        var setup = await Setup();
        return await setup.Apply(allowElevation, TestContext.Current.CancellationToken);
    }

    /// <summary>Applies the setup until <paramref name="cancellationToken"/> is canceled.</summary>
    public async Task<PackageSetupReport> ApplyUntil(CancellationToken cancellationToken)
    {
        var setup = await Setup();
        return await setup.Apply(allowElevation: true, cancellationToken);
    }

    /// <summary>Replaces a directory of the repository with a link to another one that holds the archive.</summary>
    public void LinkArchiveDirectory(string path)
    {
        WriteRepositoryFile("target/nix-1.2.3-x86_64-linux.tar.xz");
        Directory.CreateSymbolicLink(Path.Combine(_repository.Path, path), Path.Combine(_repository.Path, "target"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _repository.Dispose();
        _home.Dispose();
        Downloads.Dispose();
    }

    private async Task<PackageSetup> Setup() => new(
        await PackagesConfiguration.Read(_repository.Path, TestContext.Current.CancellationToken),
        new PackageSetupHost(
            new ExecutableMap(command => command == "nix" ? NixOnPath : "/fake/" + command), Host, Host, () => new HttpClient(Downloads, disposeHandler: false), Home, _repository.Path)
        {
            IsElevated = false,
            Platform = Platform,
        });
}
