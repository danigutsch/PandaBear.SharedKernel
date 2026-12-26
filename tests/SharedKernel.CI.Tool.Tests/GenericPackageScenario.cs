using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// An archive of one job image input in a temporary directory, the checksum list that names the input, and a Forgejo
/// instance whose registry accepts <see cref="Token"/>.
/// </summary>
internal sealed class GenericPackageScenario : IDisposable
{
    /// <summary>The token that may write the packages of the owner.</summary>
    public const string Token = "forgejo-token-canary";

    /// <summary>The address of the instance.</summary>
    public const string Instance = "https://forge.example.test";

    /// <summary>The address that the uploaded file gets.</summary>
    public const string Address = Instance + "/api/packages/team/generic/image-inputs/1/inputs.tar";

    private const string Input = "tool-assets.tar";

    private readonly TemporaryDirectory directory = new();

    /// <summary>Writes the archive and the checksum list.</summary>
    public GenericPackageScenario()
    {
        Base = directory.Path;
        var input = Encoding.UTF8.GetBytes("the tools");
        Content = ImageInputsScenario.Tar((Input, input));
        File.WriteAllBytes(Path.Combine(Base, "inputs.tar"), Content);
        File.WriteAllText(Path.Combine(Base, "SHA256SUMS"), $"{ImageInputsScenario.Hash(input)}  {Input}\n");
    }

    /// <summary>Gets the temporary directory, which is the working directory of every run.</summary>
    public string Base { get; }

    /// <summary>Gets the bytes of the archive <c>inputs.tar</c>.</summary>
    public byte[] Content { get; }

    /// <summary>Gets the SHA-256 of <see cref="Content"/>.</summary>
    public string Sha256 => ImageInputsScenario.Hash(Content);

    /// <summary>Gets the registry, which is the only network.</summary>
    public FakePackageRegistry Registry { get; } = new(Token);

    /// <summary>Gets or sets the value of <c>FORGEJO_TOKEN</c>.</summary>
    public string? EnvironmentToken { get; set; } = Token;

    /// <summary>Runs <c>upload-generic-package</c> for <c>inputs.tar</c> with its SHA-256.</summary>
    public async Task<CommandRun> Upload() => await Upload("team", "image-inputs", "1", "inputs.tar", Sha256);

    /// <summary>Runs <c>upload-generic-package</c> with the given values.</summary>
    public async Task<CommandRun> Upload(string owner, string package, string version, string file, string sha256) => await Run(
    [
        "upload-generic-package", "--forgejo", Instance, "--owner", owner, "--package", package, "--package-version", version,
        "--file", file, "--sha256", sha256,
    ]);

    /// <summary>Runs <c>fetch-image-inputs</c> for <paramref name="address"/> and <paramref name="sha256"/> into <c>fetched</c>.</summary>
    public async Task<CommandRun> Fetch(string address, string sha256) =>
        await Run(["fetch-image-inputs", "--url", address, "--sha256", sha256, "--checksums", "SHA256SUMS", "--output", "fetched"]);

    /// <summary>Deletes the temporary directory.</summary>
    public void Dispose() => directory.Dispose();

    private async Task<CommandRun> Run(string[] arguments)
    {
        var services = new CiToolServices(
            new CiMachine(new SystemProcessRunner(), PathExecutableResolver.Default, TimeProvider.System),
            () => Registry,
            CandidateDownloadLimits.Default,
            () => Registry,
            name => name == "FORGEJO_TOKEN" ? EnvironmentToken : null);
        return await RepositoryToolInvocation.Run(Base, arguments, services, TestContext.Current.CancellationToken);
    }
}
