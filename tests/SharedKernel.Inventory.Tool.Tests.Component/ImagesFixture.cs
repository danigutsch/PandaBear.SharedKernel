using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>images</c> commands against a declaration and the files next to it, with an in-memory registry, and keeps the transcript of each run.</summary>
internal sealed class ImagesFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the directory that the declaration and its files are written to.</summary>
    internal string Directory => directory.Path;

    /// <summary>Gets the registry that every run reads.</summary>
    internal FakeRegistry Registry { get; } = new();

    /// <summary>Gets or sets the per-request deadline argument, in seconds.</summary>
    internal string Timeout { get; set; } = "5";

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Writes a file next to the declaration.</summary>
    internal void Write(string name, string content)
    {
        var path = Path.Join(directory.Path, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Reads a file next to the declaration.</summary>
    internal string Read(string name) => File.ReadAllText(Path.Join(directory.Path, name));

    /// <summary>Runs <c>images &lt;verb&gt;</c> and returns the exit code and the complete transcript.</summary>
    /// <param name="verb">The words after <c>images</c>, such as <c>pins verify</c>.</param>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="extra">Further arguments.</param>
    internal async Task<(int ExitCode, string Output)> Run(string verb, string declaration, params string[] extra)
    {
        var path = Path.Join(directory.Path, "private-images.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { ImagesCommandLine.Create(new ImagesOperator(Open)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["images", .. verb.Split(' '), "--site", path, "--timeout", Timeout, .. extra]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain("private-images", StringComparison.Ordinal);
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        transcript.ShouldNotContain(FakeRegistry.Token, StringComparison.Ordinal);
        transcript.ShouldNotContain(ImagesDeclarations.Secret, StringComparison.Ordinal);
        return (result, transcript);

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
    internal async Task<(int ExitCode, string Output)> CheckStack(string compose, string env = "DATA_ROOT=.\n", string extra = "")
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
