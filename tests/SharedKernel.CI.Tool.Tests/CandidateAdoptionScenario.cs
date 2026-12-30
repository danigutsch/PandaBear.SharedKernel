using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A consumer repository that pins <see cref="PreviousVersion"/> while a release of
/// <see cref="CandidateStagingScope.Version"/> is published: a pin, central package versions, a tool manifest, a
/// solution, and one project with a publish profile. Its <c>dotnet restore</c> writes each lock file with the version
/// that <c>Directory.Packages.props</c> names at that moment, and its Git lists every file outside the local feed.
/// </summary>
internal sealed class CandidateAdoptionScenario : IDisposable
{
    /// <summary>The version the consumer pins before the adoption.</summary>
    public const string PreviousVersion = "1.2.3-alpha.3.1";

    /// <summary>The address that serves the library's global.json at the released revision.</summary>
    public const string LibraryGlobalJsonUrl =
        "https://raw.githubusercontent.com/" + CandidateStagingScope.Repository + "/" + CandidateStagingScope.Revision + "/global.json";

    private const string Props = "Directory.Packages.props";
    private const string Tools = ".config/dotnet-tools.json";

    /// <summary>Creates the consumer at <see cref="PreviousVersion"/> and the release of the new version.</summary>
    public CandidateAdoptionScenario()
    {
        Release = Scope.Pin;
        Server = FakeReleaseServer.For(Scope);
        Server.Set(LibraryGlobalJsonUrl, static () => FakeReleaseServer.Ok(Encoding.UTF8.GetBytes(CandidateStagingScope.GlobalJson)));

        var previous = Scope.CreatePin();
        previous["packageVersion"] = PreviousVersion;
        previous["packageSha256"] = new JsonObject { ["PandaBear.SharedKernel.Results." + PreviousVersion + ".nupkg"] = new string('a', 64) };
        Scope.WritePin(previous);

        Write(
            Props,
            $"""
            <Project>
              <PropertyGroup>
                <SharedKernelVersion>{PreviousVersion}</SharedKernelVersion>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="PandaBear.SharedKernel.Results" Version="$(SharedKernelVersion)" />
                <PackageVersion Include="PandaBear.SharedKernel.IO" Version="{PreviousVersion}" />
                <PackageVersion Include="Other.Package" Version="{PreviousVersion}0" />
              </ItemGroup>
            </Project>

            """);
        Write(
            Tools,
            $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "pandabear.sharedkernel.ci.tool": {
                  "version": "{{PreviousVersion}}",
                  "commands": [ "ci" ],
                  "rollForward": false
                },
                "PandaBear.SharedKernel.RepoConfig.Tool": { "version": "0.0.1-local", "commands": ["repo"] },
                "aspire.cli": {
                  "version": "17.0.1",
                  "commands": [ "aspire" ]
                }
              }
            }

            """);
        Write("Consumer.slnx", "<Solution />\n");
        Write("src/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        Write("src/App/Properties/PublishProfiles/linux-x64.pubxml", "<Project />\n");
        Write("src/App/packages.lock.json", Lock(PreviousVersion));
        Write("src/App/packages.linux-x64.lock.json", Lock(PreviousVersion));
    }

    /// <summary>Gets the roots, the feed output, and the packages of the release.</summary>
    public CandidateStagingScope Scope { get; } = new();

    /// <summary>Gets the server that answers the release and the library's global.json.</summary>
    public FakeReleaseServer Server { get; }

    /// <summary>Gets the exact bytes of the release's candidate.json.</summary>
    public byte[] Release { get; }

    /// <summary>Gets or sets the version the command is asked for.</summary>
    public string Requested { get; set; } = CandidateStagingScope.Version;

    /// <summary>Gets each <c>dotnet</c> command that ran, as its space-joined arguments, in order.</summary>
    public List<string> Dotnet { get; } = [];

    /// <summary>Gets names that Git lists besides the files on disk.</summary>
    public List<string> AlsoListed { get; } = [];

    /// <summary>Gets or sets a value indicating whether <c>dotnet restore</c> fails.</summary>
    public bool RestoreFails { get; set; }

    /// <summary>Returns the lock file text for <paramref name="version"/>.</summary>
    public static string Lock(string version) => "{ \"PandaBear.SharedKernel.Results\": \"" + version + "\" }\n";

    /// <summary>Writes <paramref name="text"/> to <paramref name="path"/>, relative to the consumer root.</summary>
    public void Write(string path, string text)
    {
        var full = Path.Combine(Scope.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    /// <summary>Reads <paramref name="path"/>, relative to the consumer root.</summary>
    public string Read(string path) => File.ReadAllText(Path.Combine(Scope.Root, path));

    /// <summary>Returns the text of every file of the consumer outside the feed, by relative path.</summary>
    public Dictionary<string, string> Files() => TrackedFiles().ToDictionary(static file => file, Read, StringComparer.Ordinal);

    /// <summary>Runs <c>adopt-candidate --forge github</c> for the released version in the consumer, with <paramref name="extra"/> arguments.</summary>
    public async Task<CommandRun> Adopt(CancellationToken ct, params string[] extra) =>
        await AdoptWithoutForge(ct, ["--forge", "github", .. extra]);

    /// <summary>Runs <c>adopt-candidate</c> for the released version in the consumer, with <paramref name="extra"/> arguments, which name the forge or leave it out.</summary>
    public async Task<CommandRun> AdoptWithoutForge(CancellationToken ct, params string[] extra) =>
        await Run(["--repository", CandidateStagingScope.Repository, .. extra], ct);

    private async Task<CommandRun> Run(string[] extra, CancellationToken ct) =>
        await RepositoryToolInvocation.Run(
            Scope.Base,
            [
                "adopt-candidate",
                "--version", Requested,
                "--output", Scope.Output,
                "--root", Scope.Root,
                .. extra,
            ],
            Process,
            CandidateStagingTestServices.Create(new CandidateGit(), Server),
            ct);

    /// <summary>Runs <c>adopt-candidate --forge github</c> without a repository in the consumer.</summary>
    public async Task<CommandRun> AdoptFromPinnedRepository(CancellationToken ct) =>
        await Run(["--forge", "github"], ct);

    /// <inheritdoc />
    public void Dispose()
    {
        Server.Dispose();
        Scope.Dispose();
    }

    private string[] TrackedFiles() =>
    [
        .. Directory.EnumerateFiles(Scope.Root, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(Scope.Root, file).Replace('\\', '/'))
            .Where(static file => !file.StartsWith(".local/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal),
    ];

    private Task<string> Process(string fileName, string[] arguments, string workingDirectory, CancellationToken ct)
    {
        workingDirectory.ShouldBe(Scope.Root);
        if (fileName == "git" && arguments is ["ls-files", ..])
        {
            return Task.FromResult(string.Concat(TrackedFiles().Concat(AlsoListed).Select(static file => file + "\0")));
        }

        fileName.ShouldBe("dotnet");
        Dotnet.Add(string.Join(' ', arguments));
        if (RestoreFails)
        {
            throw new InvalidOperationException("dotnet restore failed.");
        }

        var version = Read(Props).Contains(CandidateStagingScope.Version, StringComparison.Ordinal) ? CandidateStagingScope.Version : PreviousVersion;
        Write(arguments.Contains("-p:PublishProfile=linux-x64") ? "src/App/packages.linux-x64.lock.json" : "src/App/packages.lock.json", Lock(version));
        return Task.FromResult(string.Empty);
    }
}
