using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>
/// A temporary home for one age identity file, with a fake age-keygen that knows two made-up keys: <see cref="FakeKeys.Secret"/>
/// belongs to <see cref="TestRecipients.First"/> and <see cref="FakeKeys.Varied"/> to <see cref="TestRecipients.Second"/>.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class IdentityScenario : IDisposable
{
    /// <summary>The mode of a private file.</summary>
    public const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>The mode of a private directory.</summary>
    public const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    private readonly TemporaryDirectory home = new();

    private IdentityScenario() => Home = IO.FilePaths.ResolveLinks(home.Path);

    /// <summary>Gets the directory above the identity's directory, without a symbolic link in it.</summary>
    public string Home { get; }

    /// <summary>Gets the directory of the identity file.</summary>
    public string DirectoryPath => Path.Join(Home, "keys");

    /// <summary>Gets the path of the identity file.</summary>
    public string FilePath => Path.Join(DirectoryPath, "identity.txt");

    /// <summary>Gets the runner that answers for age-keygen.</summary>
    public ScriptedToolRunner Runner { get; } = new(Keygen);

    /// <summary>Neither the identity file nor its directory exists.</summary>
    public static IdentityScenario Empty() => new();

    /// <summary>A private directory without an identity file.</summary>
    public static IdentityScenario WithDirectory()
    {
        var scenario = new IdentityScenario();
        Directory.CreateDirectory(scenario.DirectoryPath, PrivateDirectory);
        return scenario;
    }

    /// <summary>A private identity file that holds <see cref="FakeKeys.Secret"/> in a private directory.</summary>
    public static IdentityScenario WithIdentity() => WithContent(FakeKeys.Secret + "\n");

    /// <summary>A private identity file with <paramref name="content"/> in a private directory.</summary>
    public static IdentityScenario WithContent(string content)
    {
        var scenario = WithDirectory();
        File.WriteAllText(scenario.FilePath, content);
        File.SetUnixFileMode(scenario.FilePath, PrivateFile);
        return scenario;
    }

    /// <summary>Runs <c>identity check</c> on the file with <paramref name="options"/>.</summary>
    public async Task<ToolRun> Check(params string[] options) => await Run(null, ["identity", "check", "--identity", FilePath, .. options]);

    /// <summary>Runs <c>identity restore --force</c> to the file with <paramref name="input"/> on standard input.</summary>
    public async Task<ToolRun> Restore(string input, params string[] options) => await Restore(Encoding.UTF8.GetBytes(input), options);

    /// <summary>Runs <c>identity restore --force</c> to the file with <paramref name="input"/> on standard input.</summary>
    public async Task<ToolRun> Restore(byte[] input, params string[] options) =>
        await Run(input, ["identity", "restore", "--identity", FilePath, "--force", .. options]);

    /// <summary>Runs <paramref name="arguments"/> with <paramref name="input"/> on standard input.</summary>
    public async Task<ToolRun> Run(byte[]? input, params string[] arguments) =>
        await SecretsToolHarness.Run(Home, Runner, SecretsToolHarness.ResolveAll, input, variables: null, arguments);

    /// <summary>Resolves a program like <see cref="SecretsToolHarness.ResolveAll"/> after giving the group read permission on the identity file.</summary>
    public string? ResolveAndOpenFileToOthers(string command)
    {
        File.SetUnixFileMode(FilePath, PrivateFile | UnixFileMode.GroupRead);
        return SecretsToolHarness.ResolveAll(command);
    }

    /// <inheritdoc />
    public void Dispose() => home.Dispose();

    private static ToolResult Keygen(ToolRequest request)
    {
        var text = Encoding.UTF8.GetString(request.StandardInput.Span);
        StringBuilder recipients = new();
        foreach (var line in text.Split('\n').Where(static line => line.StartsWith("AGE-", StringComparison.Ordinal)))
        {
            switch (line.Trim())
            {
                case FakeKeys.Secret:
                    recipients.Append(TestRecipients.First).Append('\n');
                    break;
                case FakeKeys.Varied:
                    recipients.Append(TestRecipients.Second).Append('\n');
                    break;
                default:
                    return ScriptedToolRunner.Result(1, string.Empty, "age-keygen: error: failed to parse input: " + line);
            }
        }

        return ScriptedToolRunner.Result(0, recipients.ToString());
    }
}
