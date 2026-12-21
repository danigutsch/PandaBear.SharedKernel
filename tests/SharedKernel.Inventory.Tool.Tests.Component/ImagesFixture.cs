using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>images</c> commands against a declaration and the files next to it, with an in-memory registry, and keeps the transcript of each run.</summary>
internal sealed class ImagesFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the directory that the declaration and its files are written to.</summary>
    public string Directory => directory.Path;

    /// <summary>Gets the registry that every run reads.</summary>
    public FakeRegistry Registry { get; } = new();

    /// <summary>Gets or sets the per-request deadline argument, in seconds.</summary>
    public string Timeout { get; set; } = "5";

    /// <summary>Gets how many times the tool opened a transport.</summary>
    public int Transports { get; private set; }

    /// <summary>Creates a fixture whose registry serves <c>web:1.2.3</c> and whose app compose file holds that tag without a digest.</summary>
    public static ImagesFixture UnpinnedWebServed()
    {
        var fixture = new ImagesFixture();
        fixture.Registry.Serve(ImagesDeclarations.Web, "1.2.3", ImagesDeclarations.Digest('a'));
        fixture.Write(ImagesDeclarations.AppCompose, ImagesDeclarations.Compose($"web={ImagesDeclarations.Web}:1.2.3"));
        return fixture;
    }

    /// <summary>Creates a fixture whose registry serves <c>web:1.2.3</c> and whose app compose file pins exactly the digest it serves.</summary>
    public static ImagesFixture PinnedWebServed()
    {
        var fixture = new ImagesFixture();
        fixture.Registry.Serve(ImagesDeclarations.Web, "1.2.3", ImagesDeclarations.Digest('a'));
        fixture.Write(ImagesDeclarations.AppCompose, ImagesDeclarations.Compose($"web={ImagesDeclarations.Pinned("web", "1.2.3", 'a')}"));
        return fixture;
    }

    /// <summary>Writes a file next to the declaration.</summary>
    public void Write(string name, string content)
    {
        var path = Path.Join(directory.Path, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Reads a file next to the declaration.</summary>
    public string Read(string name) => File.ReadAllText(Path.Join(directory.Path, name));

    /// <summary>Runs <c>images &lt;verb&gt;</c> and returns the exit code and the complete transcript.</summary>
    /// <param name="verb">The words after <c>images</c>, such as <c>pins verify</c>.</param>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="extra">Further arguments.</param>
    public async Task<(int ExitCode, string Output)> Run(string verb, string declaration, params string[] extra)
    {
        var path = Path.Join(directory.Path, "private-images.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { ImagesCommandLine.Create(new ImagesOperator(Open)) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["images", .. verb.Split(' '), "--site", path, "--timeout", Timeout, .. extra]));
        var transcript = run.Output + run.Error;
        transcript.ShouldNotContain("private-images", StringComparison.Ordinal);
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        transcript.ShouldNotContain(FakeRegistry.Token, StringComparison.Ordinal);
        transcript.ShouldNotContain(ImagesDeclarations.Secret, StringComparison.Ordinal);
        return (run.ExitCode, transcript);

        HttpMessageHandler Open()
        {
            Transports++;
            return Registry.Open();
        }
    }

    /// <summary>Writes the stack <c>app</c> and runs <c>images parity verify</c> over it.</summary>
    /// <param name="compose">The compose file.</param>
    /// <param name="env">The example file, or an empty string for none.</param>
    /// <param name="extra">Further lines of the parity section.</param>
    public async Task<(int ExitCode, string Output)> CheckStack(string compose, string env = "DATA_ROOT=.\n", string extra = "")
    {
        Write("compose/app/compose.yaml", compose);
        if (env.Length > 0)
        {
            Write("compose/app/.env.example", env);
        }

        return await Run("parity verify", ImagesDeclarations.Parity(extra));
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();
}
