using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>A temporary home for one age identity file, with a <see cref="FakeAgeTool"/>, removed on disposal.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class IdentityFileScenario : IDisposable
{
    /// <summary>The mode of a private file.</summary>
    public const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>The mode of a private directory.</summary>
    public const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    private readonly TemporaryDirectory home = new();

    private IdentityFileScenario()
    {
        Home = IO.FilePaths.ResolveLinks(home.Path);
        FilePath = Path.Join(DirectoryPath, "identity.txt");
    }

    /// <summary>Gets the directory above the identity's directory, without a symbolic link in it.</summary>
    public string Home { get; }

    /// <summary>Gets the directory of the identity file.</summary>
    public string DirectoryPath => Path.Join(Home, "keys");

    /// <summary>Gets or sets the path that is checked or restored.</summary>
    public string FilePath { get; set; }

    /// <summary>Gets the provider.</summary>
    public FakeAgeTool Age { get; } = new();

    /// <summary>Gets or sets what happens when the provider is looked up, which is after the first check of the file.</summary>
    public Action? WhenAgeIsFound { get; set; }

    /// <summary>Gets a value indicating whether the source of an identity to restore was opened.</summary>
    public bool InputOpened { get; private set; }

    /// <summary>Neither the identity file nor its directory exists.</summary>
    public static IdentityFileScenario Empty() => new();

    /// <summary>A private directory without an identity file.</summary>
    public static IdentityFileScenario WithDirectory()
    {
        var scenario = new IdentityFileScenario();
        Directory.CreateDirectory(scenario.DirectoryPath, PrivateDirectory);
        return scenario;
    }

    /// <summary>Brings the identity file into a state, and returns the path to use for it.</summary>
    public string PathFor(string kind)
    {
        switch (kind)
        {
            case "group":
                File.SetUnixFileMode(FilePath, PrivateFile | UnixFileMode.GroupRead);
                return FilePath;
            case "link":
                File.CreateSymbolicLink(FilePath + ".link", FilePath);
                return FilePath + ".link";
            case "missing":
                return FilePath + ".missing";
            case "directory":
                return DirectoryPath;
            default:
                return FilePath;
        }
    }

    /// <summary>A private identity file that holds <see cref="FakeKeys.Secret"/> in a private directory.</summary>
    public static IdentityFileScenario WithIdentity() => WithContent(FakeKeys.Secret + "\n");

    /// <summary>A private identity file with <paramref name="content"/> in a private directory.</summary>
    public static IdentityFileScenario WithContent(string content)
    {
        var scenario = WithDirectory();
        File.WriteAllText(scenario.FilePath, content);
        File.SetUnixFileMode(scenario.FilePath, PrivateFile);
        return scenario;
    }

    /// <summary>Checks the file for the identities of <paramref name="recipients"/>.</summary>
    public async Task<CommandRun> Check(params string[] recipients) =>
        await Check(new CheckIdentitySettings { IdentityPath = FilePath, Recipients = recipients });

    /// <summary>Checks that the file holds exactly one identity, and that it is the one of <paramref name="recipients"/>.</summary>
    public async Task<CommandRun> CheckSingle(params string[] recipients) =>
        await Check(new CheckIdentitySettings { IdentityPath = FilePath, Recipients = recipients, RequireSingle = true });

    private async Task<CommandRun> Check(CheckIdentitySettings settings)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await new AgeIdentityFiles(FindAge).Check(settings, output, error, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Restores the file from <paramref name="input"/>.</summary>
    public async Task<CommandRun> Restore(string input, string? recipient = null, bool force = true) =>
        await Restore(Encoding.UTF8.GetBytes(input), recipient, force);

    /// <summary>Restores the file from <paramref name="input"/>.</summary>
    public async Task<CommandRun> Restore(byte[] input, string? recipient = null, bool force = true)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var settings = new RestoreIdentitySettings
        {
            IdentityPath = FilePath,
            Recipient = recipient,
            Force = force,
            OpenIdentity = () =>
            {
                InputOpened = true;
                return new MemoryStream(input);
            },
        };
        var exitCode = await new AgeIdentityFiles(FindAge).Restore(settings, output, error, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose() => home.Dispose();

    private FakeAgeTool FindAge()
    {
        WhenAgeIsFound?.Invoke();
        return Age;
    }
}
