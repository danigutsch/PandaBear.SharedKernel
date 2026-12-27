using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A home directory whose Git configuration the step manages. Git runs there without any configuration of the real account.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class GitScenario : IDisposable
{
    /// <summary>The global configuration.</summary>
    public const string Config = ".config/git/config";

    /// <summary>The file with the identity.</summary>
    public const string Identity = ".config/git/identity";

    /// <summary>The start of the name of the recovery directory.</summary>
    public const string Recovery = ".example-recovery";

    /// <summary>The address of the managed helper.</summary>
    public const string Address = "https://git.example.invalid";

    /// <summary>The address of the second managed helper of <see cref="ApplyTwoHelpers"/>.</summary>
    public const string OtherAddress = "https://forge.example.invalid";

    private const string Defaults = ".config/example/git-defaults";
    private const string OtherHelper = ".config/example/other-credential";
    private const string OtherReset = ".config/example/other-credential-reset";
    private const string OtherProgram = ".local/bin/other-helper";
    private const string Helper = ".config/example/git-credential";
    private const string Reset = ".config/example/git-credential-reset";
    private const string Program = ".local/bin/example-helper";

    /// <summary>Creates a home directory with the program of the managed helper, and without a Git configuration.</summary>
    public GitScenario()
    {
        Home.WithSource("git-defaults", "[alias]\n\tdefault = status\n\tst = default\n")
            .WithSource("git-credential", $"[credential \"{Address}\"]\n\thelper = !~/{Program}\n")
            .WithSource("git-credential-reset", $"[credential \"{Address}\"]\n\thelper =\n");
        Script(Home.PathOf(Program), "managed");
    }

    /// <summary>The include of the defaults.</summary>
    public static string DefaultsInclude { get; } = Include(Defaults);

    /// <summary>The include of the identity.</summary>
    public static string IdentityInclude { get; } = Include(Identity);

    /// <summary>The include that clears earlier helpers of the managed address.</summary>
    public static string ResetInclude { get; } = Include(Reset);

    /// <summary>The include of the managed helper.</summary>
    public static string HelperInclude { get; } = Include(Helper);

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets the names of the recovery directory.</summary>
    public string[] Retained => Directory.Exists(RecoveryPath) ? [.. Directory.GetFiles(RecoveryPath).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)] : [];

    /// <summary>Gets the path of the recovery directory of the global configuration.</summary>
    public string RecoveryPath => Home.PathOf($".config/git/{Recovery}-config");

    /// <summary>Returns the lines that include a file.</summary>
    public static string Include(string file) => $"[include]\n    path = ~/{file}\n";

    /// <summary>Creates what decides the place of a helper for the managed address.</summary>
    public static GitHelperOrder Order(GitProgram program) => new(program, new GitCredentialDeclaration(Address, "helper", "reset"), ["helper", "reset"], static _ => { });

    /// <summary>Writes the global configuration. A name in braces becomes the path of a helper with that name.</summary>
    public GitScenario WithConfig(string content) => With(Config, content);

    /// <summary>Writes a file of the home directory. A name in braces becomes the path of a helper with that name.</summary>
    public GitScenario With(string name, string content)
    {
        Home.WithInstalled(name, WithHelpers(content), HomeFileModes.OwnerOnly);
        return this;
    }

    /// <summary>Creates the step for the global configuration.</summary>
    public HomeFilesStep Step(bool hasCredential = true, params string[] signingKeys) => Home.Step(new HomeFilesDeclaration(
        [
            new HomeFile("git-defaults", Defaults, "managed"),
            new HomeFile("git-credential-reset", Reset, "managed"),
            new HomeFile("git-credential", Helper, hasCredential ? "git-credential" : "managed"),
            new HomeFile("git-defaults", Config, "git-home"),
        ],
        git: new GitDeclaration(Recovery, Defaults, Identity, hasCredential ? [new GitCredentialDeclaration(Address, Helper, Reset)] : null, signingKeys)));

    /// <summary>Applies the step for the global configuration, which must succeed, and returns the step.</summary>
    public async Task<HomeFilesStep> Apply(bool hasCredential = true, params string[] signingKeys)
    {
        var step = Step(hasCredential, signingKeys);
        var report = await StepRun.Apply(step);
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason ?? Installed());
        return step;
    }

    /// <summary>Applies the step with a managed helper for each of two addresses, which must succeed. The second helper answers <c>other</c>.</summary>
    public async Task<HomeFilesStep> ApplyTwoHelpers()
    {
        Home.WithSource("other-credential", $"[credential \"{OtherAddress}\"]\n\thelper = !~/{OtherProgram}\n")
            .WithSource("other-credential-reset", $"[credential \"{OtherAddress}\"]\n\thelper =\n");
        Script(Home.PathOf(OtherProgram), "other");
        var step = Home.Step(new HomeFilesDeclaration(
            [
                new HomeFile("git-defaults", Defaults, "managed"),
                new HomeFile("git-credential-reset", Reset, "managed"),
                new HomeFile("git-credential", Helper, "git-credential"),
                new HomeFile("other-credential-reset", OtherReset, "managed"),
                new HomeFile("other-credential", OtherHelper, "git-credential"),
                new HomeFile("git-defaults", Config, "git-home"),
            ],
            git: new GitDeclaration(
                Recovery, Defaults, Identity, [new GitCredentialDeclaration(Address, Helper, Reset), new GitCredentialDeclaration(OtherAddress, OtherHelper, OtherReset)])));
        var report = await StepRun.Apply(step);
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason ?? Installed());
        return step;
    }

    /// <summary>Gets the includes of the second managed helper, as a new configuration has them.</summary>
    public static string OtherIncludes { get; } = Include(OtherReset) + Include(OtherHelper);

    /// <summary>Returns the global configuration.</summary>
    public string Installed() => Home.Installed(Config);

    /// <summary>Returns the value that Git uses, or an empty text.</summary>
    public async Task<string> Value(string key)
    {
        var output = await Git(null, "config", "--get", key);
        return output.TrimEnd('\n');
    }

    /// <summary>Checks the value that Git uses.</summary>
    public async Task ShouldHaveValue(string key, string expected)
    {
        var value = await Value(key);
        value.ShouldBe(expected);
    }

    /// <summary>Checks which helper answers Git first for an address.</summary>
    /// <param name="address">The address.</param>
    /// <param name="expected">The name of the helper.</param>
    /// <param name="repository">The repository that Git runs in, or <see langword="null"/>.</param>
    public async Task ShouldAskFirst(string address, string expected, string? repository = null)
    {
        var helper = await FirstHelper(address, repository);
        helper.ShouldBe(expected);
    }

    private async Task<string> FirstHelper(string address, string? repository)
    {
        if (repository is not null)
        {
            _ = await Git(null, "init", "--quiet", Home.PathOf(repository));
        }

        const string password = "password=";
        var answer = await Git($"url={address}\n\n", "-C", repository is null ? Home.Home : Home.PathOf(repository), "credential", "fill");
        return answer.Split('\n').FirstOrDefault(static line => line.StartsWith(password, StringComparison.Ordinal))?[password.Length..] ?? string.Empty;
    }

    /// <inheritdoc />
    public void Dispose() => Home.Dispose();

    private static void Script(string path, string name) =>
        FakeExecutable.WriteScript(path, $"echo username=example\necho password={name}\n");

    private string WithHelpers(string content)
    {
        while (content.IndexOf('{', StringComparison.Ordinal) is >= 0 and var open)
        {
            var close = content.IndexOf('}', open, StringComparison.Ordinal);
            var path = Home.PathOf($"helpers/{content[(open + 1)..close]}");
            Script(path, content[(open + 1)..close]);
            content = content[..open] + path + content[(close + 1)..];
        }

        return content;
    }

    private async Task<string> Git(string? input, params string[] arguments)
    {
        ProcessStartInfo start = new("/usr/bin/git", arguments) { WorkingDirectory = Home.Home };
        start.Environment.Clear();
        start.Environment["HOME"] = Home.Home;
        start.Environment["PATH"] = "/usr/bin:/bin";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        var result = await new BoundedProcessRunner().Capture(
            start, Encoding.UTF8.GetBytes(input ?? string.Empty), 64 * 1024, 64 * 1024, TestContext.Current.CancellationToken);
        return Encoding.UTF8.GetString(result.StandardOutput.Span);
    }
}
