using System.Text.Json.Nodes;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// A home directory, a repository that declares external assets, and fakes for the network and the decoding programs.
/// Every asset is installed on the platform <c>linux-x64</c> unless the scenario names another one.
/// </summary>
internal sealed class ExternalsScenario : IDisposable
{
    private readonly TemporaryDirectory _home = new();
    private readonly TemporaryDirectory _repository = new();
    private readonly JsonArray _archives = [];
    private readonly JsonArray _executables = [];
    private readonly HttpClient _client;

    /// <summary>Creates an empty home and an empty declaration; <c>xz</c> and <c>bzip2</c> are on the path.</summary>
    public ExternalsScenario() => _client = new HttpClient(Downloads, disposeHandler: false);

    /// <summary>Gets the served release assets.</summary>
    public AssetDownloads Downloads { get; } = new();

    /// <summary>Gets the programs on the path.</summary>
    public ExecutableMap Programs { get; } = new(new Dictionary<string, string>
    {
        ["xz"] = Program("xz"),
        ["bzip2"] = Program("bzip2"),
    });

    /// <summary>Gets what the programs do when they run.</summary>
    public FakeDecoder Decoder { get; } = new();

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Gets the repository root.</summary>
    public string Repository => _repository.Path;

    /// <summary>Gets or sets the platform that the engine installs for.</summary>
    public string Platform { get; set; } = "linux-x64";

    /// <summary>Gets or sets the sizes above which an asset is refused.</summary>
    public ExternalLimits Limits { get; set; } = ExternalLimits.Default;

    /// <summary>Gets everything below the home directory as sorted forward-slash paths.</summary>
    public string[] HomePaths =>
        [.. Directory.EnumerateFileSystemEntries(Home, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None })
            .Select(path => Path.GetRelativePath(Home, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];

    /// <summary>Returns the absolute path that a fake program has.</summary>
    public static string Program(string name) => Path.Combine(Path.GetTempPath(), "fake", name);

    /// <summary>Returns the only previous tree that is kept beside a target.</summary>
    public string Previous(string target) =>
        Directory.GetDirectories(Path.GetDirectoryName(Target(target))!, Path.GetFileName(target) + ".previous-*").ShouldHaveSingleItem();

    /// <summary>Returns the absolute path of a target.</summary>
    public string Target(string target) => Path.Combine(Home, target);

    /// <summary>Declares an archive that is served under the target's file name; the test may change the returned entry.</summary>
    public JsonObject Archive(string target, byte[] content, string treeSha256)
    {
        var entry = Asset(target, content);
        entry["treeSha256"] = treeSha256;
        _archives.Add(entry);
        return entry;
    }

    /// <summary>Declares the sample tool as a gzip-compressed archive whose top-level directory is stripped.</summary>
    public async Task<JsonObject> ToolArchive(string target)
    {
        var entry = Archive(target, ExternalSamples.TarGzip(ExternalSamples.Tool), await ToolTreeSha256());
        entry["stripComponents"] = 1;
        return entry;
    }

    /// <summary>Returns the digest of the installed sample tool.</summary>
    public static async Task<string> ToolTreeSha256() => await ExternalSamples.TreeSha256(
        [.. ExternalSamples.Tool.Select(static item => item with { Name = item.Name["tool-1.0/".Length..] })]);

    /// <summary>Declares an executable that is served under the target's file name; the test may change the returned entry.</summary>
    public JsonObject Executable(string target, byte[] content, byte[] installed, string format = "raw", string? member = null)
    {
        var entry = Asset(target, content);
        entry["installedSha256"] = ExternalSamples.Sha256(installed);
        entry["format"] = format;
        if (member is not null)
        {
            entry["member"] = member;
        }

        _executables.Add(entry);
        return entry;
    }

    /// <summary>Plans the declared assets.</summary>
    public async Task<ExternalAssetPlan> Plan() =>
        await Engine().Plan(await Configuration(), TestContext.Current.CancellationToken);

    /// <summary>Installs the declared assets.</summary>
    public async Task<ExternalAssetReport> Apply() =>
        await Engine().Apply(await Configuration(), TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        Downloads.Dispose();
        _home.Dispose();
        _repository.Dispose();
    }

    private JsonObject Asset(string target, byte[] content)
    {
        var name = Path.GetFileName(target);
        Downloads.Serve(name, content);
        return new JsonObject { ["target"] = target, ["url"] = "https://assets.test/" + name, ["sha256"] = ExternalSamples.Sha256(content) };
    }

    /// <summary>Creates the engine over the fakes.</summary>
    /// <param name="home">The home directory instead of <see cref="Home"/>.</param>
    /// <param name="repository">The repository root instead of <see cref="Repository"/>.</param>
    public ExternalAssetInstaller Engine(string? home = null, string? repository = null) =>
        new(_client, new ExternalDecoder(Programs, Decoder.Run), home ?? Home, repository ?? Repository, Platform, Limits);

    /// <summary>Declares an archive with one text file for <c>share/tool</c>, which only <c>xz</c> can decode.</summary>
    /// <param name="format">The declared format, or <see langword="null"/> for none.</param>
    public async Task DecodedArchive(string? format)
    {
        var entry = Archive("share/tool", ExternalSamples.Xz, await ExternalSamples.TreeSha256(new ArchiveItem("readme.txt", "read me")));
        Decoder.Decodes(ExternalSamples.Xz, ExternalSamples.Tar(new ArchiveItem("readme.txt", "read me")));
        if (format is not null)
        {
            entry["format"] = format;
        }
    }

    /// <summary>Writes the declaration to the repository and reads it.</summary>
    public async Task<ExternalsConfiguration> Configuration()
    {
        var document = new JsonObject { ["version"] = 1, ["archives"] = _archives.DeepClone(), ["executables"] = _executables.DeepClone() };
        var path = Path.Combine(Repository, ExternalsConfiguration.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, document.ToJsonString());
        var result = await ExternalsConfiguration.Read(Repository, TestContext.Current.CancellationToken);
        return result.ShouldBeSuccess();
    }
}
