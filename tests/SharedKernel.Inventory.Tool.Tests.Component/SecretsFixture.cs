using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>secrets</c> commands against a declaration and the files next to it, with a fake <c>sops</c>, and keeps the transcript of each run.</summary>
internal sealed class SecretsFixture : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the directory that the declaration and its files are written to.</summary>
    internal string Directory => directory.Path;

    /// <summary>Gets the fake program.</summary>
    internal FakeSops Sops { get; } = new();

    /// <summary>Writes a file next to the declaration.</summary>
    /// <param name="name">The relative path, with <c>/</c> separators.</param>
    /// <param name="content">The text.</param>
    internal void Write(string name, string content)
    {
        var path = Path.Join(directory.Path, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Writes bytes to a file next to the declaration.</summary>
    internal void WriteBytes(string name, byte[] content) => File.WriteAllBytes(Path.Join(directory.Path, name), content);

    /// <summary>Reads a file next to the declaration.</summary>
    internal string Read(string name) => File.ReadAllText(Path.Join(directory.Path, name));

    /// <summary>Runs one <c>secrets</c> command and returns the exit code and the complete transcript.</summary>
    /// <param name="verb">The words after <c>secrets</c>, such as <c>files verify</c>.</param>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="missing">Points the command at a declaration that does not exist.</param>
    /// <param name="declarationPath">The file the command reads; unless it is the default, the test has written it already.</param>
    internal async Task<(int ExitCode, string Output)> Run(string verb, string declaration, bool missing = false, string declarationPath = "private-secrets.yml")
    {
        var path = Path.Join(directory.Path, declarationPath);
        if (!missing && declarationPath == "private-secrets.yml")
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { SecretsHygieneCommandLine.Create(new SecretsFilesOperator(Sops, Sops)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["secrets", .. verb.Split(' '), "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain(Path.GetFileNameWithoutExtension(declarationPath), StringComparison.Ordinal);
        transcript.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return (result, transcript);
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();
}
