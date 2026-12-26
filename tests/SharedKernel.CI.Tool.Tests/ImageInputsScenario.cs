using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// The inputs of a job image in a temporary directory: two files, one in a subdirectory, the checksum list that names
/// them, and a server that serves an archive of them at one address.
/// </summary>
internal sealed class ImageInputsScenario : IDisposable
{
    /// <summary>The address that the server answers with the archive.</summary>
    public const string Address = "https://packages.example.test/api/packages/owner/generic/image-inputs/1/inputs.tar";

    /// <summary>The input at the top level of the inputs directory.</summary>
    public const string Tool = "tool-assets.tar";

    /// <summary>The input in a subdirectory.</summary>
    public const string Package = "ubuntu/zsh_5.9-8_amd64.deb";

    private readonly TemporaryDirectory directory = new();

    /// <summary>Writes the two inputs and the checksum list that names them.</summary>
    public ImageInputsScenario()
    {
        Base = directory.Path;
        Inputs = Path.Combine(Base, "inputs");
        Checksums = Path.Combine(Base, "recipe", "SHA256SUMS");
        Archive = Path.Combine(Base, "inputs.tar");
        Output = Path.Combine(Base, "fetched");
        Directory.CreateDirectory(Path.Combine(Inputs, "ubuntu"));
        Directory.CreateDirectory(Path.GetDirectoryName(Checksums)!);
        File.WriteAllBytes(Path.Combine(Inputs, Tool), Files[Tool]);
        File.WriteAllBytes(Path.Combine(Inputs, Package), Files[Package]);

        // WHY: The list is in the order of the recipe, not of the archive, so the test proves the archive order is its own.
        File.WriteAllText(Checksums, $"{Hash(Files[Package])}  {Package}\n{Hash(Files[Tool])}  {Tool}\n");
    }

    /// <summary>Gets the content of each input by its path in the checksum list.</summary>
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal)
    {
        [Tool] = Encoding.UTF8.GetBytes("the tools"),
        [Package] = Encoding.UTF8.GetBytes("a distribution package"),
    };

    /// <summary>Gets the temporary directory, which is the working directory of every run.</summary>
    public string Base { get; }

    /// <summary>Gets the directory that holds the inputs.</summary>
    public string Inputs { get; }

    /// <summary>Gets the checksum list.</summary>
    public string Checksums { get; }

    /// <summary>Gets the archive that <see cref="Pack"/> writes.</summary>
    public string Archive { get; }

    /// <summary>Gets the directory that <see cref="Fetch(byte[])"/> writes.</summary>
    public string Output { get; }

    /// <summary>Gets the server, which records every request.</summary>
    public FakeReleaseServer Server { get; } = new();

    /// <summary>Returns the lowercase SHA-256 of <paramref name="content"/>.</summary>
    public static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Returns a tar archive of <paramref name="entries"/> in the given order.</summary>
    public static byte[] Tar(params (string Name, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Gnu, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var data = new MemoryStream(content);
                writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, name) { DataStream = data });
            }
        }

        return stream.ToArray();
    }

    /// <summary>Returns an archive that holds exactly the listed inputs.</summary>
    public byte[] ListedArchive() => Tar((Package, Files[Package]), (Tool, Files[Tool]));

    /// <summary>Runs <c>pack-image-inputs</c> into <see cref="Archive"/>.</summary>
    public async Task<CommandRun> Pack() => await Run(["pack-image-inputs", "--checksums", Checksums, "--inputs", "inputs", "--output", "inputs.tar"]);

    /// <summary>Serves <paramref name="archive"/> and runs <c>fetch-image-inputs</c> with its SHA-256.</summary>
    public async Task<CommandRun> Fetch(byte[] archive) => await Fetch(archive, Hash(archive));

    /// <summary>Serves <paramref name="archive"/> and runs <c>fetch-image-inputs</c> with <paramref name="sha256"/> and <paramref name="options"/>.</summary>
    public async Task<CommandRun> Fetch(byte[] archive, string sha256, params string[] options)
    {
        Server.Set(Address, () => FakeReleaseServer.Ok(archive));
        return await Run(["fetch-image-inputs", "--url", Address, "--sha256", sha256, "--checksums", Checksums, "--output", "fetched", .. options]);
    }

    /// <summary>Runs the tool in <see cref="Base"/> with <see cref="Server"/> as the only network.</summary>
    public async Task<CommandRun> Run(string[] arguments)
    {
        var services = new CiToolServices(
            new CiMachine(new SystemProcessRunner(), PathExecutableResolver.Default, TimeProvider.System),
            () => Server,
            CandidateDownloadLimits.Default,
            static () => throw new InvalidOperationException("The image input commands call no API."),
            static _ => null);
        return await RepositoryToolInvocation.Run(Base, arguments, services, TestContext.Current.CancellationToken);
    }

    /// <summary>Returns the files under <see cref="Output"/> by their path with <c>/</c> separators.</summary>
    public Dictionary<string, byte[]> Fetched() =>
        Directory.Exists(Output)
            ? Directory.EnumerateFiles(Output, "*", SearchOption.AllDirectories).ToDictionary(
                file => Path.GetRelativePath(Output, file).Replace('\\', '/'), File.ReadAllBytes, StringComparer.Ordinal)
            : [];

    /// <summary>Deletes the temporary directory.</summary>
    public void Dispose() => directory.Dispose();
}
