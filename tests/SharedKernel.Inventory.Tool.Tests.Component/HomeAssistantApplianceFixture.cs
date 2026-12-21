using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the normal accounts and camera commands against a stateful loopback appliance and rejects any transcript that discloses a private value.</summary>
internal sealed class HomeAssistantApplianceFixture : IDisposable
{
    /// <summary>The synthetic password of the first declared person.</summary>
    public const string AlexPassword = "alex-fixture-secret";
    /// <summary>The synthetic password of the second declared person.</summary>
    public const string BlakePassword = "blake-fixture-secret";
    /// <summary>The synthetic application password of the camera.</summary>
    public const string CameraPassword = "camera-fixture-secret";
    /// <summary>The synthetic address of the camera.</summary>
    public const string CameraAddress = "camera.fixture.test";
    /// <summary>Two declared people.</summary>
    public const string People = """
        people:
          - username: alex
            name: Alex Example
            passwordRef: PERSON_ALEX
          - username: blake
            name: Blake Example
            passwordRef: PERSON_BLAKE
        """;
    /// <summary>The declared camera.</summary>
    public const string Camera = """
        camera:
          name: Hall camera
          address: camera.fixture.test
          username: viewer
          passwordRef: CAMERA_CREDENTIAL
          port: 4444
          streamPath: /video/mjpeg
          stillPath: /video/snapshot
          verifyCertificate: false
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>The configuration section with a published address that the appliance's fake answers like a reverse proxy.</summary>
    public const string ConfigurationSection = """
        configuration:
          directory: ha-config
          ingress: INGRESS
        """;
    /// <summary>The proxy settings of the declared <c>http.yaml</c>.</summary>
    public const string HttpYaml = "http:\n  use_x_forwarded_for: true\n  trusted_proxies:\n    - 192.0.2.34\n";
    /// <summary>Another declared file, which the delivery merges into <c>configuration.yaml</c>.</summary>
    public const string RecorderYaml = "recorder:\n  commit_interval: 5\n";

    /// <summary>Gets the directory that the configuration section names.</summary>
    public string ConfigDirectory => Path.Join(directory.Path, "ha-config");

    /// <summary>Gets the path of a scratch file next to the declaration.</summary>
    public string Scratch(string name) => Path.Join(directory.Path, name);

    /// <summary>Gets or sets how long the tool waits for the appliance's restart.</summary>
    public HomeAssistantPolling Polling { get; set; } = new(TimeSpan.FromMilliseconds(5), TimeSpan.FromSeconds(3));

    /// <summary>Gets the appliance that answers the tool.</summary>
    public FakeHomeAssistant Appliance { get; } = new();

    /// <summary>Gets the environment that the tool may read.</summary>
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal)
    {
        ["OWNER_CREDENTIAL"] = FakeHomeAssistant.OwnerPassword,
        ["PERSON_ALEX"] = AlexPassword,
        ["PERSON_BLAKE"] = BlakePassword,
        ["ADMIN_CREDENTIAL"] = FakeHomeAssistant.AdministratorPassword,
        ["READER_CREDENTIAL"] = FakeHomeAssistant.ReaderPassword,
        ["CAMERA_CREDENTIAL"] = CameraPassword
    };

    /// <summary>Gets or sets a value indicating whether the tool reads the process environment instead of the fixture's secrets.</summary>
    public bool UseEnvironment { get; set; }

    /// <summary>Gets the references that the tool asked for, in order.</summary>
    public List<string> SecretReads { get; } = [];

    /// <summary>Builds a declaration for this appliance with the given sections.</summary>
    public string Declaration(string? people = People, string? camera = Camera, string? extra = null)
        => $"""
            version: 1
            endpoint: {Appliance.Endpoint}
            owner:
              username: {FakeHomeAssistant.OwnerLogin}
              name: Declared site owner
              language: en
              passwordRef: OWNER_CREDENTIAL
            administrator:
              username: {FakeHomeAssistant.AdministratorLogin}
              name: Declared administrator
              passwordRef: ADMIN_CREDENTIAL
            reader:
              username: {FakeHomeAssistant.ReaderLogin}
              name: Declared reader
              passwordRef: READER_CREDENTIAL
            location:
              latitude: 42.34567
              longitude: -98.45678
              elevation: 35
              country: US
              time_zone: America/Chicago
            {people}
            {camera}
            {extra}
            """;

    /// <summary>Creates a fixture whose configuration directory holds the two declared files.</summary>
    public static async Task<HomeAssistantApplianceFixture> WithConfigurationFiles()
    {
        var fixture = new HomeAssistantApplianceFixture();
        try
        {
            await HomeAssistantConfigSetup.Files(fixture);
            return fixture;
        }
        catch
        {
            fixture.Dispose();
            throw;
        }
    }

    /// <summary>Runs one command and returns its exit code and complete transcript.</summary>
    public async Task<(int ExitCode, string Output)> Run(string group, string verb, string? declaration = null, bool reset = false, params string[] extra)
    {
        var path = Path.Join(directory.Path, "private-site.yml");
        await File.WriteAllTextAsync(path, declaration ?? Declaration(), TestContext.Current.CancellationToken);
        var appliance = UseEnvironment ? new HomeAssistantAppliance() : new HomeAssistantAppliance(() => new FakeHomeAssistantTransport(Appliance.Core), reference =>
        {
            SecretReads.Add(reference);
            return Secrets.GetValueOrDefault(reference);
        }, Polling);
        var root = new RootCommand { HomeAssistantCommandLine.Create(null, appliance) };
        string[] arguments = ["home-assistant", group, verb, "--site", path, .. reset ? new[] { "--reset-password" } : [], .. extra];
        var run = await InventoryCommandHarness.Capture(root.Parse(arguments));
        var transcript = run.Output + run.Error;
        foreach (var value in new[] { AlexPassword, BlakePassword, CameraPassword, CameraAddress, FakeHomeAssistant.OwnerPassword, FakeHomeAssistant.AdministratorPassword, FakeHomeAssistant.ReaderPassword, "access-", "refresh-", "private", "code-" })
        {
            transcript.ShouldNotContain(value, StringComparison.Ordinal);
        }

        if (!Appliance.RefuseRevocation)
        {
            Appliance.Outstanding.ShouldBeEmpty();
        }

        return (run.ExitCode, transcript);
    }

    /// <summary>Removes the temporary declaration and stops the appliance.</summary>
    public void Dispose()
    {
        directory.Dispose();
        Appliance.Dispose();
    }
}
