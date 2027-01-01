using System.CommandLine;
using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Runs the tool in process against a fake GitHub and temporary directories.</summary>
internal sealed class ToolHarness : IDisposable
{
    private readonly TemporaryDirectory _home = new();

    /// <summary>Creates a harness whose working directory is a fresh directory.</summary>
    public ToolHarness()
    {
        WorkingDirectory = Path.Combine(_home.Path, "work");
        Directory.CreateDirectory(WorkingDirectory);
    }

    /// <summary>Gets the fake GitHub that the tool talks to.</summary>
    public FakeGitHub GitHub { get; } = new();

    /// <summary>Gets the home directory.</summary>
    public string Home => _home.Path;

    /// <summary>Gets or sets the home directory that the tool is told, in place of <see cref="Home"/>. It is empty when the account has none.</summary>
    public string? ToldHome { get; set; }

    /// <summary>Gets the working directory.</summary>
    public string WorkingDirectory { get; set; }

    /// <summary>Gets the credential directory of the README, below the home directory. The tool learns it only from <c>--directory</c>.</summary>
    public string Credentials => Path.Combine(Home, ".local", "share", "github-app");

    /// <summary>Gets a path below the working directory.</summary>
    public string InWork(string name) => Path.Combine(WorkingDirectory, name);

    /// <summary>Writes a valid key to the working directory and returns its path.</summary>
    public string WriteKey(string name = "downloaded.pem")
    {
        var path = InWork(name);
        File.WriteAllText(path, TestKeys.PrivatePem);
        return path;
    }

    /// <summary>Stores credentials in <see cref="Credentials"/>.</summary>
    public void Install()
    {
        new CredentialFiles(Credentials).Install(new AppCredentials(11, 22), TestKeys.PrivatePem, overwrite: false);
    }

    /// <summary>Writes <c>token</c> to the working directory with <paramref name="mode"/> and returns its path.</summary>
    [UnsupportedOSPlatform("windows")]
    public string WriteTokenFile(string content, UnixFileMode mode)
    {
        var path = InWork("token");
        File.WriteAllText(path, content);
        File.SetUnixFileMode(path, mode);
        return path;
    }

    /// <summary>Gets the time that the tool is told.</summary>
    public static DateTimeOffset Now { get; } = new(2026, 12, 23, 10, 30, 5, TimeSpan.Zero);

    /// <summary>Gets the token file that the settings of <see cref="WriteSettings"/> name by default.</summary>
    public string TokenFile => Path.Combine(Home, ".cache", "github-app", "token");

    /// <summary>Gets settings that name two repositories, three permissions and <see cref="TokenFile"/>.</summary>
    public const string Settings = """{"version":1,"repositories":["Sample.Repository","other-repository"],"permissions":{"pull_requests":"write","contents":"write","metadata":"read"},"tokenFile":"~/.cache/github-app/token"}""";

    /// <summary>Writes <paramref name="json"/> as the settings file and returns its path.</summary>
    public string WriteSettings(string json = Settings)
    {
        var path = Path.Combine(Home, "token-settings.json");
        File.WriteAllText(path, json);
        return path;
    }

    /// <summary>Writes an owner-only <see cref="TokenFile"/> in an owner-only directory, last written at <paramref name="written"/>.</summary>
    [UnsupportedOSPlatform("windows")]
    public void WriteHomeToken(DateTimeOffset written)
    {
        var directory = Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!).FullName;
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.WriteAllText(TokenFile, FakeGitHub.Secret + "\n");
        File.SetUnixFileMode(TokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.SetLastWriteTimeUtc(TokenFile, written.UtcDateTime);
    }

    /// <summary>Gets the environment variables that the tool is told.</summary>
    public Dictionary<string, string> Variables { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the token that cancels a run, in place of the token of the test.</summary>
    public CancellationToken? Cancellation { get; set; }

    /// <summary>Runs the tool with <paramref name="arguments"/>.</summary>
    public async Task<ToolResult> Run(params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var machine = new GitHubAppCommandLine
        {
            WorkingDirectory = WorkingDirectory,
            HomeDirectory = ToldHome ?? Home,
            CreateClient = GitHub.CreateClient,
            Time = new FixedTime(Now),
            ReadVariable = name => Variables.GetValueOrDefault(name),
        };
        var exitCode = await machine
            .Create()
            .Parse(arguments)
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, Cancellation ?? TestContext.Current.CancellationToken);
        return new ToolResult(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose() => _home.Dispose();
}
