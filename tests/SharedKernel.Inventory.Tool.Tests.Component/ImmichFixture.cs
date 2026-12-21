using System.CommandLine;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the Immich commands against an in-memory instance and rejects any transcript that discloses a password, a key, a client secret or an access token.</summary>
internal sealed class ImmichFixture : IDisposable
{
    /// <summary>The address of the break-glass administrator.</summary>
    public const string AdminEmail = "ops@example.test";
    /// <summary>Synthetic declaration with every section.</summary>
    public const string Declaration = """
        version: 1
        server: https://photos.example.test
        admin:
          email: ops@example.test
          name: Site Admin
          passwordRef: IMMICH_PASSWORD_REF
          admins:
            - alice@example.test
            - bob@example.test
        settings:
          oauth:
            enabled: true
            issuerUrl: https://auth.example.test/application/o/photos/
            clientId: photos
            clientSecretRef: IMMICH_SECRET_REF
            scope: openid email profile
            buttonText: Sign in with Example
            autoRegister: true
            autoLaunch: false
            mobileOverrideEnabled: false
            mobileRedirectUri: ""
          storageTemplate:
            enabled: true
            template: "{{y}}/{{y}}-{{MM}}-{{dd}}/{{filename}}"
          backup:
            database:
              enabled: true
              cronExpression: "0 02 * * *"
              keepLastAmount: 14
          machineLearning:
            urls:
              - http://ml.example.test:3003
          ffmpeg:
            accel: qsv
            accelDecode: true
          job:
            thumbnailGeneration:
              concurrency: 2
            videoConversion:
              concurrency: 1
        photos:
          apiKeyRef: IMMICH_KEY_REF
          email: photos@example.test
          deviceId: test-device
          ignoreDirectories:
            - "@eaDir"
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes the fixture with the credentials in its environment.</summary>
    public ImmichFixture()
    {
        Environment = new(StringComparer.Ordinal) { ["IMMICH_PASSWORD_REF"] = FakeImmich.Password, ["IMMICH_SECRET_REF"] = FakeImmich.ClientSecret, ["IMMICH_KEY_REF"] = FakeImmich.ApiKey };
        Source = Path.Join(directory.Path, "source");
        Directory.CreateDirectory(Source);
    }

    /// <summary>Gets the source that a test cancels to interrupt a running command.</summary>
    public CancellationTokenSource Stop { get; private set; } = new();

    /// <summary>Replaces the stop source after a test interrupted a command, so that the next command runs.</summary>
    public void ResetStop()
    {
        Stop.Dispose();
        Stop = new();
    }

    /// <summary>Gets the instance that answers the tool.</summary>
    public FakeImmich Server { get; } = new();

    /// <summary>Gets the environment variables the tool can read.</summary>
    public Dictionary<string, string> Environment { get; }

    /// <summary>Gets the temporary root that holds the declaration, the source folder and any report.</summary>
    public string Root => directory.Path;

    /// <summary>Gets the import source folder.</summary>
    public string Source { get; }

    /// <summary>Gets how many times the tool asked for a credential.</summary>
    public int SecretReads { get; private set; }

    /// <summary>Creates a fixture whose instance already has its administrator.</summary>
    public static ImmichFixture Seeded()
    {
        var fixture = new ImmichFixture();
        ImmichImportFiles.Seed(fixture);
        return fixture;
    }

    /// <summary>Creates a seeded fixture whose source folder holds the synthetic camera files.</summary>
    public static ImmichFixture SeededWithCamera()
    {
        var fixture = Seeded();
        ImmichImportFiles.Camera(fixture);
        return fixture;
    }

    /// <summary>Runs one command with the default declaration and returns its exit code and complete transcript.</summary>
    public async Task<(int ExitCode, string Output)> Run(string group, string verb, params string[] arguments)
        => await RunWith(Declaration, [group, verb, "--site", "{site}", .. arguments], CancellationToken.None);

    /// <summary>Runs one command against the given declaration text.</summary>
    public async Task<(int ExitCode, string Output)> RunWith(string declaration, string[] arguments, CancellationToken cancel, bool bom = false)
    {
        var path = Path.Join(directory.Path, "private-immich.yml");
        await File.WriteAllBytesAsync(path, [.. (bom ? Encoding.UTF8.Preamble.ToArray() : []), .. Encoding.UTF8.GetBytes(declaration)], TestContext.Current.CancellationToken);
        var root = new RootCommand { ImmichCommandLine.Create(new ImmichAdminOperator(Open, Secret), new ImmichWindowOperator(Open, Secret), new ImmichImportOperator(Open, Secret)) };
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, TestContext.Current.CancellationToken);
        var run = await InventoryCommandHarness.Capture(root.Parse(["immich", .. arguments.Select(argument => argument == "{site}" ? path : argument)]), linked.Token);
        var transcript = run.Output + run.Error;
        string[] secrets = [FakeImmich.Password, FakeImmich.ClientSecret, FakeImmich.ApiKey, "wrong-password", "private-immich", "literal", .. Server.IssuedTokens];
        foreach (var secret in secrets)
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (run.ExitCode, transcript);

        string? Secret(string reference)
        {
            SecretReads++;
            return Environment.GetValueOrDefault(reference);
        }

        HttpMessageHandler Open() => new DelegateHttpMessageHandler(Server.Handle);
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose()
    {
        Stop.Dispose();
        directory.Dispose();
    }
}
