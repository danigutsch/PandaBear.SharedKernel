namespace SharedKernel.Packages.Tests.Unit;

/// <summary>A repository with a declaration and a signing key, a home directory, and the fake host that the setup prepares.</summary>
internal sealed class PackageSetupScenario : IDisposable
{
    /// <summary>The content of the tracked signing key.</summary>
    public const string Key = "synthetic key";

    /// <summary>The installed path of the signing key.</summary>
    public const string KeyPath = "/etc/apt/keyrings/vendor.asc";

    /// <summary>The installed path of the source list.</summary>
    public const string ListPath = "/etc/apt/sources.list.d/vendor.list";

    /// <summary>The declared source line for the codename of the fake host.</summary>
    public const string SourceLine = "deb [arch=amd64 signed-by=/etc/apt/keyrings/vendor.asc] https://packages.example.com/apt example main\n";

    /// <summary>The section that declares the vendor apt repository.</summary>
    public static readonly string VendorSource =
        $$"""{"apt":[{"name":"vendor","keyFile":"files/vendor.asc","keySha256":"{{ExternalSamples.Sha256("synthetic key"u8.ToArray())}}","uri":"https://packages.example.com/apt","suite":"{codename}","components":["main"],"architectures":["amd64"]}]}""";

    private readonly ConfigurationRepository _repository;
    private readonly TemporaryDirectory _home = new();

    /// <summary>Writes a declaration of <paramref name="packages"/> and any further <paramref name="sections"/>.</summary>
    public PackageSetupScenario(string packages, string sections = "")
    {
        _repository = ConfigurationRepository.Create($$"""{"version":1,"packages":{{packages}}{{(sections.Length == 0 ? "" : "," + sections)}}}""");
        WriteKey(Key);
    }

    /// <summary>Gets the fake host.</summary>
    public FakeUbuntu Host { get; } = new();

    /// <summary>Gets the served downloads.</summary>
    public AssetDownloads Downloads { get; } = new();

    /// <summary>Gets how many download clients were created.</summary>
    public int Clients { get; private set; }

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Gets the path of the tracked signing key.</summary>
    public string KeyFile => Path.Combine(_repository.Path, "files", "vendor.asc");

    /// <summary>Gets or sets the programs that are not on <c>PATH</c>.</summary>
    public IReadOnlyList<string> NotOnPath { get; set; } = [];

    /// <summary>Creates a scenario that declares only the vendor apt repository.</summary>
    public static PackageSetupScenario WithVendorSource(string packages = "{}") => new(packages, $"\"sources\":{VendorSource}");

    /// <summary>Creates a scenario that declares the Flatpak remote <c>apps</c>, with any further <paramref name="members"/>.</summary>
    public static PackageSetupScenario WithRemote(string packages = "{}", string members = "") => new(
        packages, $$""" "sources":{"flatpak":[{"name":"apps","url":"https://apps.example.com/repo/apps.flatpakrepo"{{members}}}]}""");

    /// <summary>Creates a scenario that declares a connection of <c>tool:hardware-observe</c>, with an optional slot member.</summary>
    public static PackageSetupScenario WithConnection(string slot) =>
        new("{}", $$""" "snapConnections":[{"snap":"tool","plug":"hardware-observe"{{slot}}}]""");

    /// <summary>Creates a scenario that declares Node 24 as a mise tool.</summary>
    public static PackageSetupScenario WithNode() => new("{}", """ "mise":{"tools":[{"name":"node","version":"24"}]}""");

    /// <summary>Creates a scenario that declares an apt package with a pinned file, which is served.</summary>
    public static PackageSetupScenario WithDownload(string architecture = "amd64")
    {
        var content = "synthetic package"u8.ToArray();
        var scenario = new PackageSetupScenario(
            """{"apt":["tool=1.2.3-1"]}""",
            $$""" "downloads":{"apt":[{"name":"tool","version":"1.2.3-1","architecture":"{{architecture}}","url":"https://example.com/tool.deb","sha256":"{{ExternalSamples.Sha256(content)}}"}]}""");
        scenario.Downloads.Serve("tool.deb", content);
        return scenario;
    }

    /// <summary>Replaces the tracked signing key.</summary>
    public void WriteKey(string content) => ConfigurationRepository.Write(_repository.Path, "files/vendor.asc", System.Text.Encoding.UTF8.GetBytes(content));

    /// <summary>Makes the host match the declared vendor repository, with its index.</summary>
    public void InstallVendorSource()
    {
        Host.SetFile(KeyPath, Key);
        Host.SetFile(ListPath, SourceLine);
        Host.SetFile(Host.Index, "index");
    }

    /// <summary>Makes the current account own a Homebrew installation in <paramref name="prefix"/>.</summary>
    public void InstallHomebrew(string prefix)
    {
        foreach (var path in new[] { Home, prefix, prefix + "/bin/brew" })
        {
            Host.SetFile(path, string.Empty, FakeUbuntu.Account + ":" + FakeUbuntu.Account + ":81ed");
        }
    }

    /// <summary>Creates the setup as a step of a convergence run.</summary>
    public async Task<PackagesStep> Step(bool allowElevation = true) => new(await Setup(), allowElevation);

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

    /// <inheritdoc />
    public void Dispose()
    {
        _repository.Dispose();
        _home.Dispose();
        Downloads.Dispose();
    }

    private async Task<PackageSetup> Setup() => new(
        await PackagesConfiguration.Read(_repository.Path, TestContext.Current.CancellationToken),
        new PackageSetupHost(new ExecutableMap(Resolve), Host, Host, CreateClient, Home, _repository.Path) { IsElevated = false, SystemRoot = Home });

    private string? Resolve(string command) => NotOnPath.Contains(command) ? null : "/fake/" + command;

    private HttpClient CreateClient()
    {
        Clients++;
        return new HttpClient(Downloads, disposeHandler: false);
    }
}
