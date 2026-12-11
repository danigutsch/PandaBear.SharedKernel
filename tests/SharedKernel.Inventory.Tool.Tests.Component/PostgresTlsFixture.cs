using System.CommandLine;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>postgres tls</c> commands in a temporary directory, with a clock the test chooses, and keeps nothing outside that directory.</summary>
internal sealed class PostgresTlsFixture : IDisposable
{
    /// <summary>The default declaration: one address and one DNS name.</summary>
    internal const string Declaration = "version: 1\nsubject: pg-primary\nnames:\n  - 192.0.2.34\n  - db.example.test\ndays: 3650\n";

    private static readonly string[] RotateArgument = ["--rotate"];

    private readonly TemporaryDirectory directory = new();
    private readonly List<(string Path, UnixFileMode Mode)> restore = [];

    /// <summary>Gets the temporary directory.</summary>
    internal string Directory => directory.Path;

    /// <summary>Gets the moment that minting reports, with whole seconds.</summary>
    internal DateTimeOffset Now { get; } = DateTimeOffset.FromUnixTimeSeconds(TimeProvider.System.GetUtcNow().ToUnixTimeSeconds());

    /// <summary>Gets the path of a file or directory under the temporary directory.</summary>
    /// <param name="name">The relative name.</param>
    internal string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Mints with the default declaration into <paramref name="output"/>.</summary>
    /// <param name="output">The output directory, relative to the temporary directory.</param>
    /// <param name="declaration">The declaration text.</param>
    /// <param name="rotate">Whether <c>--rotate</c> is passed.</param>
    /// <param name="at">The clock, or <see langword="null"/> for <see cref="Now"/>.</param>
    internal async Task<(int ExitCode, string Output)> Mint(string output, string declaration = Declaration, bool rotate = false, DateTimeOffset? at = null)
        => await Run(["mint", "--site", PathOf("private-pg.yml"), "--output", PathOf(output), .. rotate ? RotateArgument : []], declaration, at);

    /// <summary>Verifies the material in <paramref name="material"/>.</summary>
    /// <param name="material">The directory, relative to the temporary directory.</param>
    /// <param name="declaration">The declaration text.</param>
    /// <param name="at">The clock, or <see langword="null"/> for <see cref="Now"/>.</param>
    internal async Task<(int ExitCode, string Output)> Verify(string material, string declaration = Declaration, DateTimeOffset? at = null)
        => await Run(["verify", "--site", PathOf("private-pg.yml"), "--material", PathOf(material)], declaration, at);

    /// <summary>Copies one file between two material directories.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="from">The source directory.</param>
    /// <param name="to">The target directory.</param>
    internal void Copy(string name, string from, string to) => File.Copy(PathOf($"{from}/{name}"), PathOf($"{to}/{name}"), true);

    /// <summary>Reads a file as text.</summary>
    /// <param name="name">The relative name.</param>
    internal string Text(string name) => File.ReadAllText(PathOf(name));

    /// <summary>Reads a file as bytes.</summary>
    /// <param name="name">The relative name.</param>
    internal byte[] Bytes(string name) => File.ReadAllBytes(PathOf(name));

    /// <summary>Reads every file of a directory, by name.</summary>
    /// <param name="name">The relative name of the directory.</param>
    internal Dictionary<string, byte[]> Snapshot(string name)
        => System.IO.Directory.GetFiles(PathOf(name)).ToDictionary(static p => Path.GetFileName(p), File.ReadAllBytes);

    /// <summary>Deletes a file, or a directory with everything in it.</summary>
    /// <param name="name">The relative name.</param>
    internal void Delete(string name)
    {
        if (System.IO.Directory.Exists(PathOf(name)))
        {
            System.IO.Directory.Delete(PathOf(name), true);
        }
        else
        {
            File.Delete(PathOf(name));
        }
    }

    /// <summary>Replaces a file's content.</summary>
    /// <param name="name">The relative name.</param>
    /// <param name="content">The new text.</param>
    internal void Replace(string name, string content)
    {
        File.WriteAllText(PathOf(name), content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(PathOf(name), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>Overwrites a file with no bytes.</summary>
    /// <param name="name">The relative name.</param>
    internal void Empty(string name) => File.WriteAllBytes(PathOf(name), []);

    /// <summary>Changes one base64 character inside the signature of a certificate file.</summary>
    /// <param name="name">The relative name.</param>
    internal void Tamper(string name)
    {
        var lines = File.ReadAllLines(PathOf(name));
        var last = lines.Length - 2;
        lines[last] = string.Concat(lines[last].AsSpan(0, 6), lines[last][6] == 'A' ? "B" : "A", lines[last].AsSpan(7));
        File.WriteAllLines(PathOf(name), lines);
    }

    /// <summary>Parses a certificate file.</summary>
    /// <param name="name">The relative name.</param>
    internal X509Certificate2 Certificate(string name) => X509Certificate2.CreateFromPem(File.ReadAllText(PathOf(name)));

    /// <summary>Gets the permissions of a file or directory.</summary>
    /// <param name="name">The relative name.</param>
    [UnsupportedOSPlatform("windows")]
    internal UnixFileMode Mode(string name) => File.GetUnixFileMode(PathOf(name));

    /// <summary>Sets the permissions of a file or directory, and puts the owner's access back when the fixture is disposed.</summary>
    /// <param name="name">The relative name.</param>
    /// <param name="mode">The permissions.</param>
    [UnsupportedOSPlatform("windows")]
    internal void SetMode(string name, UnixFileMode mode)
    {
        restore.Add((PathOf(name), File.GetUnixFileMode(PathOf(name))));
        File.SetUnixFileMode(PathOf(name), mode);
    }

    /// <summary>Returns whether this process can open a file, which a process with extra privileges can even without permissions.</summary>
    /// <param name="name">The relative name.</param>
    internal bool CanRead(string name)
    {
        try
        {
            using var stream = File.OpenRead(PathOf(name));
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Returns whether this process can create a file in a directory.</summary>
    /// <param name="name">The relative name.</param>
    internal bool CanWrite(string name)
    {
        try
        {
            var probe = PathOf($"{name}/probe");
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Creates a directory.</summary>
    /// <param name="name">The relative name.</param>
    internal void Create(string name) => System.IO.Directory.CreateDirectory(PathOf(name));

    /// <summary>Moves a file and links the old name to its new place.</summary>
    /// <param name="name">The relative name that becomes a link.</param>
    /// <param name="target">The relative name that it is moved to.</param>
    [UnsupportedOSPlatform("windows")]
    internal void MoveAndLink(string name, string target)
    {
        File.Move(PathOf(name), PathOf(target));
        File.CreateSymbolicLink(PathOf(name), PathOf(target));
    }

    /// <summary>Writes a file.</summary>
    /// <param name="name">The relative name.</param>
    /// <param name="content">The text.</param>
    internal void Put(string name, string content) => File.WriteAllText(PathOf(name), content);

    /// <summary>Verifies against a declaration file that does not exist, with the operator that the real tool uses.</summary>
    /// <param name="material">The directory, relative to the temporary directory.</param>
    internal async Task<(int ExitCode, string Output)> VerifyWithoutDeclaration(string material)
        => await Run(["verify", "--site", PathOf("private-pg.yml"), "--material", PathOf(material)], null, null, useDefaultOperator: true);

    /// <summary>Mints with an operator that creates the identity the test supplies.</summary>
    /// <param name="output">The output directory, relative to the temporary directory.</param>
    /// <param name="create">Creates the identity.</param>
    internal async Task<(int ExitCode, string Output)> MintWith(string output, Func<PostgresTlsDeclaration, DateTimeOffset, PostgresTlsIdentity> create)
        => await Run(["mint", "--site", PathOf("private-pg.yml"), "--output", PathOf(output)], Declaration, null, create);

    /// <summary>Mints with the site's credentials options, so that the store options can be given.</summary>
    /// <param name="store">The synthetic site store.</param>
    /// <param name="destination">The destination options.</param>
    internal async Task<(int ExitCode, string Output)> MintInto(CustodyStore store, params string[] destination)
    {
        this.store = store;
        return await Run(["mint", "--site", PathOf("private-pg.yml"), .. destination, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity], Declaration, null);
    }

    /// <summary>Mints with a store option but without the credentials options.</summary>
    /// <param name="destination">The destination options.</param>
    internal async Task<(int ExitCode, string Output)> MintWithoutCredentials(params string[] destination)
        => await Run(["mint", "--site", PathOf("private-pg.yml"), .. destination], Declaration, null);

    /// <summary>Verifies with a store source but without the credentials options.</summary>
    /// <param name="source">The source options.</param>
    internal async Task<(int ExitCode, string Output)> VerifyWithoutCredentials(params string[] source)
        => await Run(["verify", "--site", PathOf("private-pg.yml"), .. source], Declaration, null);

    /// <summary>Verifies a pair that the store holds, with the site's credentials options.</summary>
    /// <param name="store">The synthetic site store.</param>
    /// <param name="source">The source options.</param>
    internal async Task<(int ExitCode, string Output)> VerifyFromStore(CustodyStore store, params string[] source)
    {
        this.store = store;
        return await Run(["verify", "--site", PathOf("private-pg.yml"), .. source, "--credentials", Path.Join(store.Root, "credentials.yml"), "--credentials-identity", store.Identity], Declaration, null);
    }

    private CustodyStore? store;

    private async Task<(int ExitCode, string Output)> Run(string[] arguments, string? declaration, DateTimeOffset? at, Func<PostgresTlsDeclaration, DateTimeOffset, PostgresTlsIdentity>? create = null, bool useDefaultOperator = false)
    {
        if (declaration is null)
        {
            File.Delete(PathOf("private-pg.yml"));
        }
        else
        {
            await File.WriteAllTextAsync(PathOf("private-pg.yml"), declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { PostgresTlsCommandLine.Create(useDefaultOperator ? null : new PostgresTlsOperator(new FixedTimeProvider(at ?? Now), create)) };
        if (store is not null)
        {
            new CustodyOptions().Attach(root, store.Tools);
        }

        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["postgres", "tls", .. arguments]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain("PRIVATE KEY", StringComparison.Ordinal);
        transcript.ShouldNotContain("private-pg", StringComparison.Ordinal);
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        ShouldHoldNoKey(transcript);
        return (result, transcript);
    }

    private void ShouldHoldNoKey(string transcript)
    {
        foreach (var path in System.IO.Directory.GetFiles(directory.Path, "server.key", SearchOption.AllDirectories))
        {
            if (!CanRead(Path.GetRelativePath(directory.Path, path)))
            {
                continue;
            }

            foreach (var line in File.ReadAllLines(path).Where(static l => l.Length > 8 && !l.StartsWith("-----", StringComparison.Ordinal)))
            {
                transcript.ShouldNotContain(line, StringComparison.Ordinal);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (var (path, mode) in restore.AsEnumerable().Reverse())
            {
                File.SetUnixFileMode(path, mode);
            }
        }

        directory.Dispose();
    }
}
