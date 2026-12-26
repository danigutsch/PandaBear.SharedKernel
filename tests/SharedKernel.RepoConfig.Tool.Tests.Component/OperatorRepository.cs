using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A repository of an operator with a throwaway SSH signing key, which a private global configuration selects. The tool runs as a process of its own, because it uses the
/// Git configuration of its environment, and that must never be the one of this machine.
/// </summary>
internal sealed class OperatorRepository : IDisposable
{
    private readonly Testing.TemporaryGitRepository _repository = new();
    private readonly TemporaryDirectory _files = new();
    private readonly Dictionary<string, string?> _environment;

    private OperatorRepository() => _environment = new Dictionary<string, string?>(_repository.GitEnvironment, StringComparer.Ordinal)
    {
        ["GH_TOKEN"] = "credential-marker",
        ["GNUPGHOME"] = At("gnupg"),
        ["SSH_AUTH_SOCK"] = null,
        ["GIT_CONFIG_PARAMETERS"] = null,
        ["GIT_CONFIG_GLOBAL"] = At("operator-configuration"),
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Creates a repository with one unsigned commit and a trusted key.</summary>
    public static async Task<OperatorRepository> WithUnsignedHead()
    {
        var repository = new OperatorRepository();
        await repository._repository.Initialize(Cancellation);
        var key = repository.At("operator");
        var keygen = PathExecutableResolver.Default.Resolve("ssh-keygen");
        var created = await TestProcess.Run(keygen, repository._files.Path, ["-q", "-t", "ed25519", "-N", "", "-f", key], Cancellation);
        created.ExitCode.ShouldBe(0, created.StandardError);
        await File.WriteAllTextAsync(repository.At("allowed"), await SignatureProfileTestRepository.SignerEntry(key), Cancellation);
        await repository.Git("config", "--global", "gpg.format", "ssh");
        await repository.Git("config", "--global", "user.signingkey", key);
        await repository.Git("config", "--global", "gpg.ssh.allowedSignersFile", repository.At("allowed"));
        await repository._repository.Commit("tracked", "text\n", "feat: unsigned change", Cancellation);
        return repository;
    }

    /// <summary>Returns a path outside the checkout.</summary>
    public string At(string name) => Path.Join(_files.Path, name);

    /// <summary>Runs Git in the checkout.</summary>
    public async Task<string> Git(params string[] arguments)
    {
        var result = await TestGit.TryRun(_repository.RootPath, arguments, Cancellation, _environment);
        result.ExitCode.ShouldBe(0, result.StandardError);
        return result.StandardOutput.Trim();
    }

    /// <summary>Puts a recording program before the programs of this machine.</summary>
    [UnsupportedOSPlatform("windows")]
    public RecordingFakeExecutable AddProgram(string name, string body)
    {
        var program = new RecordingFakeExecutable(At("programs"), name, exitCode: 0, body);
        _environment["PATH"] = At("programs") + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        return program;
    }

    /// <summary>Puts a program that leaves a file before the programs of this machine, into the checkout.</summary>
    /// <returns>The path of the file that the program leaves.</returns>
    [UnsupportedOSPlatform("windows")]
    public string PlantProgram(string name)
    {
        var marker = At("planted-ran");
        var directory = Path.Join(_repository.RootPath, ".venv", "bin");
        FakeExecutable.WriteMarker(Path.Join(directory, name), marker);
        _environment["PATH"] = directory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        return marker;
    }

    /// <summary>Gets the checkout.</summary>
    public string Checkout => _repository.RootPath;

    /// <summary>Runs the tool in the checkout.</summary>
    public async Task<CommandRun> Run(params string[] arguments) => await RunIn(_repository.RootPath, arguments);

    /// <summary>Runs the tool in a directory outside the checkout.</summary>
    public async Task<CommandRun> RunOutside(params string[] arguments) => await RunIn(_files.Path, arguments);

    /// <inheritdoc />
    public void Dispose()
    {
        _files.Dispose();
        _repository.Dispose();
    }

    private async Task<CommandRun> RunIn(string directory, string[] arguments)
    {
        var dotnet = PathExecutableResolver.Default.Resolve("dotnet");
        var result = await TestProcess.Run(
            dotnet, directory, [typeof(RepoConfigCommandLine).Assembly.Location, .. arguments], Cancellation, _environment);
        return new CommandRun(result.ExitCode, result.StandardOutput, result.StandardError);
    }
}
