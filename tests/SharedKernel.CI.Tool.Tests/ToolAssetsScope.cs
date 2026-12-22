using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// An input directory that holds a stand-in tool executable and a native library, and the paths that
/// <c>pack-tool-assets</c> writes, all under one temporary directory.
/// </summary>
internal sealed class ToolAssetsScope : IDisposable
{
    private const string Revision = "0123456789abcdef0123456789abcdef01234567";
    private const string Version = "1.2.3-alpha.4.1";

    private const UnixFileMode DataMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode ExecutableMode = DataMode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Creates the input directory with an executable file and a library file.</summary>
    public ToolAssetsScope()
    {
        Base = directory.Path;
        Input = Path.Combine(Base, "published");
        Output = Path.Combine(Base, "assets");
        Directory.CreateDirectory(Input);
        var executable = Path.Combine(Input, "inventory");
        File.WriteAllBytes(executable, Executable);
        var library = Path.Combine(Input, "libe_sqlite3.so");
        File.WriteAllBytes(library, Library);

        // WHY: Windows has no Unix file modes, so the executable bit is only set, and only checked, elsewhere.
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(executable, ExecutableMode);
            File.SetUnixFileMode(library, DataMode);
        }
    }

    /// <summary>Gets the mode a packed data file has.</summary>
    public static UnixFileMode PackedDataMode => DataMode;

    /// <summary>Gets the mode a packed executable has where the file system has Unix modes, and the data mode where it has none.</summary>
    public static UnixFileMode PackedExecutableMode => OperatingSystem.IsWindows() ? DataMode : ExecutableMode;

    /// <summary>Gets the bytes of the stand-in tool executable.</summary>
    public static byte[] Executable { get; } = Encoding.ASCII.GetBytes("#!/bin/sh\necho native tool\n");

    /// <summary>Gets the bytes of the stand-in native library.</summary>
    public static byte[] Library { get; } = Encoding.ASCII.GetBytes("ELF library bytes");

    /// <summary>Gets the temporary directory that holds everything.</summary>
    public string Base { get; }

    /// <summary>Gets the directory of published tool files that is packed.</summary>
    public string Input { get; }

    /// <summary>Gets the directory that receives the archive and the manifest.</summary>
    public string Output { get; }

    /// <summary>Gets the path of the archive that packing writes.</summary>
    public string Archive => Path.Combine(Output, "tool-assets-linux-x64.tar");

    /// <summary>Gets the path of the manifest that packing writes.</summary>
    public string Manifest => Path.Combine(Output, "tool-assets.json");

    /// <summary>Runs <c>pack-tool-assets</c> on <see cref="Input"/>.</summary>
    public async Task<CommandRun> Pack() => await RepositoryToolInvocation.Run(
        Base,
        ["pack-tool-assets", "--input", Input, "--output", Output, "--version", Version, "--revision", Revision, "--platform", "linux-x64"],
        new ProcessLog().Run,
        TestContext.Current.CancellationToken);

    /// <summary>Runs <c>pack-tool-assets</c> on <see cref="Input"/> with the given identifying arguments.</summary>
    /// <param name="version">The package version.</param>
    /// <param name="revision">The library revision.</param>
    /// <param name="platform">The runtime identifier.</param>
    public async Task<CommandRun> Pack(string version, string revision, string platform) => await RepositoryToolInvocation.Run(
        Base,
        ["pack-tool-assets", "--input", Input, "--output", Output, "--version", version, "--revision", revision, "--platform", platform],
        new ProcessLog().Run,
        TestContext.Current.CancellationToken);

    /// <summary>Runs <c>verify-tool-assets</c> with a pinned hash on the archive and manifest that packing wrote.</summary>
    /// <param name="sha256">The hash the consumer pinned.</param>
    public async Task<CommandRun> Verify(string sha256) => await RepositoryToolInvocation.Run(
        Base,
        ["verify-tool-assets", "--manifest", Manifest, "--archive", Archive, "--sha256", sha256],
        new ProcessLog().Run,
        TestContext.Current.CancellationToken);

    /// <summary>Reads the manifest that packing wrote, lets <paramref name="edit"/> change it, and writes it back.</summary>
    /// <param name="edit">Changes the parsed manifest.</param>
    public async Task EditManifest(Action<JsonObject> edit)
    {
        var json = await File.ReadAllTextAsync(Manifest, TestContext.Current.CancellationToken);
        var manifest = JsonNode.Parse(json)!.AsObject();
        edit(manifest);
        await File.WriteAllTextAsync(Manifest, manifest.ToJsonString(), TestContext.Current.CancellationToken);
    }

    /// <summary>Runs <c>verify-tool-assets</c> on the archive and manifest that packing wrote.</summary>
    public async Task<CommandRun> Verify() => await RepositoryToolInvocation.Run(
        Base,
        ["verify-tool-assets", "--manifest", Manifest, "--archive", Archive],
        new ProcessLog().Run,
        TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();
}
