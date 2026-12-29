namespace SharedKernel.Packages.Tests.Unit;

/// <summary>A repository with a declaration, a home directory, and the fake desktop that the setup prepares.</summary>
internal sealed class DesktopScenario : IDisposable
{
    /// <summary>The native prefix of Homebrew on the platform of a new scenario.</summary>
    public const string Prefix = "/opt/homebrew";

    private readonly ConfigurationRepository _repository;
    private readonly TemporaryDirectory _home = new();

    /// <summary>Writes a declaration of <paramref name="packages"/> and any further <paramref name="sections"/>, for macOS with Homebrew.</summary>
    public DesktopScenario(string packages, string sections = "")
    {
        _repository = ConfigurationRepository.Create($$"""{"version":1,"packages":{{packages}}{{(sections.Length == 0 ? "" : "," + sections)}}}""");
        InstallHomebrew(Prefix, Prefix);
    }

    /// <summary>Gets the fake host.</summary>
    public FakeDesktop Host { get; } = new();

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Gets or sets the home directory that the host names, or <see langword="null"/> for <see cref="Home"/>.</summary>
    public string? HostHome { get; set; }

    /// <summary>Gets or sets the platform of the host.</summary>
    public string Platform { get; set; } = "osx-arm64";

    /// <summary>Gets or sets whether the run is elevated.</summary>
    public bool IsElevated { get; set; }

    /// <summary>Gets or sets the programs that are not on <c>PATH</c>, which holds every other program, also a planted <c>brew</c>.</summary>
    public IReadOnlyList<string> NotOnPath { get; set; } = [];

    /// <summary>Creates a desktop whose Homebrew may start <c>sudo</c>, with a package of Homebrew, a crate, and a PowerShell module.</summary>
    /// <param name="sudoMode">What <c>stat</c> prints for <c>sudo</c>.</param>
    public static DesktopScenario WithBrewSudo(string sudoMode = "89ed")
    {
        DesktopScenario scenario = new(
            """{"brew":["example-tool"],"cargo":["example=1.2.3"]}""",
            """ "brew":{"allowSudo":true},"powershellModules":[{"name":"Example","minimumVersion":"1.0.0","repository":"PSGallery"}]""");
        scenario.Host.Owners["/usr/bin/sudo"] = sudoMode;
        return scenario;
    }

    /// <summary>Creates a scenario on a Windows desktop.</summary>
    public static DesktopScenario Windows(string packages, string sections = "") => new(packages, sections) { Platform = "win-x64" };

    /// <summary>Creates a desktop on which the account 501 runs the setup and <c>example-service</c>, 502, owns the Homebrew.</summary>
    public static DesktopScenario ServiceOwned(string section, string packages)
    {
        DesktopScenario scenario = new(packages, section);
        scenario.Host.AccountIds["example-service"] = "502";
        scenario.Host.Owners[Prefix] = "502";
        scenario.Host.Owners[Prefix + "/bin/brew"] = "502";
        return scenario;
    }

    /// <summary>Returns the command line that installs one WinGet package.</summary>
    public static string WingetInstall(string id) =>
        $"/fake/winget install --id {id} --exact --source winget --no-upgrade --silent --disable-interactivity --accept-package-agreements --accept-source-agreements";

    /// <summary>Returns the distinct paths from which a program with the file name <paramref name="name"/> ran.</summary>
    public string[] ProgramsNamed(string name) =>
        [.. Host.Runs.Select(static run => run.FileName).Where(program => Path.GetFileName(program) == name).Distinct()];

    /// <summary>Makes the current account own a Homebrew installation.</summary>
    public void InstallHomebrew(string prefix, string ownedPath)
    {
        Host.Owners[Home] = Host.Account;
        Host.Owners[ownedPath] = Host.Account;
        Host.Owners[prefix + "/bin/brew"] = Host.Account;
    }

    /// <summary>Plans the setup without changing anything.</summary>
    public async Task<PackageSetupPlan> Plan()
    {
        var setup = await Setup();
        return await setup.Plan(TestContext.Current.CancellationToken);
    }

    /// <summary>Applies the setup.</summary>
    public async Task<PackageSetupReport> Apply(bool allowElevation = false)
    {
        var setup = await Setup();
        return await setup.Apply(allowElevation, TestContext.Current.CancellationToken);
    }

    /// <summary>Creates the setup of the host.</summary>
    public async Task<PackageSetup> Setup() => new(await Configuration(), CreateHost());

    /// <summary>Reads the declaration.</summary>
    public async Task<PackagesConfiguration> Configuration() => await PackagesConfiguration.Read(_repository.Path, TestContext.Current.CancellationToken);

    /// <summary>Describes the fake host to the setup.</summary>
    public PackageSetupHost CreateHost() => new(
        new ExecutableMap(command => NotOnPath.Contains(command) ? null : "/fake/" + command),
        Host, Host, static () => throw new InvalidOperationException("Nothing is downloaded."), HostHome ?? Home, _repository.Path)
    {
        Platform = Platform,
        IsElevated = IsElevated,
        RunWithInput = Host.RunWithInput,
        SystemRoot = Home,
    };

    /// <inheritdoc />
    public void Dispose()
    {
        _repository.Dispose();
        _home.Dispose();
    }
}
