using System.CommandLine;
using System.Formats.Tar;
using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Runs <c>externals</c> against a temporary repository that bundles its archives and a temporary home directory.</summary>
internal sealed class ExternalsHarness : IDisposable
{
    private readonly TemporaryDirectory _repository = new();
    private readonly TemporaryDirectory _home = new();
    private readonly List<string> _archives = [];

    /// <summary>Gets the repository root.</summary>
    public string Repository => _repository.Path;

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Writes the configuration file.</summary>
    public void Configure(string json)
    {
        Directory.CreateDirectory(Path.Combine(Repository, ".config"));
        File.WriteAllText(Path.Combine(Repository, ExternalsConfiguration.RelativePath), json);
    }

    /// <summary>Declares a bundled archive that installs one file, with a wrong pin when <paramref name="valid"/> is <see langword="false"/>. The content is always an uncompressed tar.</summary>
    public async Task Bundle(string target, bool valid = true, string format = "tar")
    {
        var name = Path.GetFileName(target);
        var archive = Path.Combine(Repository, name + ".tar");
        using (var expected = new TemporaryDirectory())
        {
            var file = Path.Combine(expected.Path, "file.txt");
            await File.WriteAllTextAsync(file, name);
            var writer = new TarWriter(File.Create(archive));
            await using (writer.ConfigureAwait(false))
            {
                await writer.WriteEntryAsync(file, "file.txt");
            }

            var sha256 = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(archive)));
            var treeSha256 = await FileTree.Digest(expected.Path, TestContext.Current.CancellationToken);
            _archives.Add(
                $$"""{"target":"{{target}}","url":"https://assets.test/{{name}}","sha256":"{{(valid ? sha256 : new string('0', 64))}}","treeSha256":"{{treeSha256}}","localSource":"{{name}}.tar","format":"{{format}}"}""");
        }

        Configure($$"""{"version":1,"archives":[{{string.Join(',', _archives)}}]}""");
    }

    /// <summary>Runs the command for the repository and the home directory.</summary>
    public async Task<CommandRun> Run(params string[] arguments) =>
        await RunExactly(["externals", "--root", Repository, "--home", Home, .. arguments]);

    /// <summary>Runs the tool with exactly these arguments, from the repository, with the home directory as the user's home.</summary>
    public async Task<CommandRun> RunExactly(params string[] arguments) => await Invoke(
        PackagesCommandLine.Create(
            Repository, new ExecutableMap(static _ => null), ScriptedProcessRunner.InOrder(), installer: ScriptedProcessRunner.InOrder(), homeDirectory: Home),
        arguments);

    /// <summary>Runs a command and returns its exit code and text.</summary>
    public static async Task<CommandRun> Invoke(Command command, params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await command
            .Parse(arguments)
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _repository.Dispose();
        _home.Dispose();
    }
}
