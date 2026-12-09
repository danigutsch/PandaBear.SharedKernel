using System.CommandLine;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a synthetic site to a temporary directory and runs the <c>profile</c> and <c>catalog</c> commands against it.</summary>
internal sealed class GeneratorFixture : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the site directory.</summary>
    internal string Directory => directory.Path;

    /// <summary>Creates a fixture holding the inputs of <paramref name="site"/>.</summary>
    /// <param name="site">The synthetic site.</param>
    internal static GeneratorFixture For(SyntheticSite site)
    {
        var fixture = new GeneratorFixture();
        foreach (var (path, text) in site.Files)
        {
            fixture.Write(path, text);
        }

        return fixture;
    }

    /// <summary>Writes a file with line feeds only.</summary>
    /// <param name="path">The repository-relative path.</param>
    /// <param name="text">The content.</param>
    internal void Write(string path, string text)
    {
        var full = Path.Join(Directory, path);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, Utf8.GetBytes(text.ReplaceLineEndings("\n")));
    }

    /// <summary>Replaces the first occurrence of a text in a file, and fails when it is not there.</summary>
    internal void Edit(string path, string old, string replacement)
    {
        var text = Read(path);
        text.ShouldContain(old, StringComparison.Ordinal);
        Write(path, text.Replace(old, replacement, StringComparison.Ordinal));
    }

    /// <summary>Reads a file as UTF-8 text.</summary>
    internal string Read(string path) => Utf8.GetString(File.ReadAllBytes(Path.Join(Directory, path)));

    /// <summary>Reads a file's bytes.</summary>
    internal byte[] Bytes(string path) => File.ReadAllBytes(Path.Join(Directory, path));

    /// <summary>Returns whether a file exists.</summary>
    internal bool Exists(string path) => File.Exists(Path.Join(Directory, path));

    /// <summary>Describes every file below the site as path and content hash, so that a test can prove that nothing was created, changed or removed.</summary>
    internal Dictionary<string, string> Snapshot()
        => System.IO.Directory.EnumerateFiles(Directory, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(Directory, file), file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))), StringComparer.Ordinal);

    /// <summary>Runs a generator command against <c>site.yaml</c>.</summary>
    /// <param name="arguments">The command words and options, without <c>--site</c>.</param>
    internal async Task<GeneratorRun> Run(params string[] arguments)
    {
        var root = new RootCommand { ProfileCommandLine.Create(), CatalogCommandLine.Create() };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse([.. arguments, "--site", Path.Join(Directory, "site.yaml")]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var run = new GeneratorRun(exit, output.ToString(), error.ToString());
        run.Transcript.ShouldNotContain(Directory, StringComparison.Ordinal);
        return run;
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();
}
