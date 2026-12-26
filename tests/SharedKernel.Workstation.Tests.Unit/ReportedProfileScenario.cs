using System.Runtime.Versioning;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A PowerShell that names a chosen file as the profile of the user. It parses with the real one.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ReportedProfileScenario : IDisposable
{
    /// <summary>The managed script.</summary>
    public const string Script = ".config/example/profile.ps1";

    /// <summary>The file name of every profile.</summary>
    public const string Name = "Microsoft.PowerShell_profile.ps1";

    /// <summary>The profile below the home directory.</summary>
    public const string Profile = ".config/powershell/" + Name;

    /// <summary>The content of the managed script.</summary>
    public const string Content = "Set-Alias example Get-ChildItem\n";

    /// <summary>Why a test that needs the real parser is skipped.</summary>
    public const string UnavailableReason = "Linux with PowerShell 7.4 or later is not available.";

    private readonly TemporaryDirectory _outside = new();
    private readonly List<string> _notes = [];

    /// <summary>Gets whether the real parser is there and the temporary directory has no link in its path.</summary>
    public static bool IsAvailable => OperatingSystem.IsLinux() && PowerShell.IsAvailable;

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; } = new();

    /// <summary>Gets the notes of the last plans.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>Gets a directory outside the home directory.</summary>
    public string Outside => _outside.Path;

    /// <summary>Gets a profile outside the home directory.</summary>
    public string Redirected => Path.Join(Outside, "PowerShell", Name);

    /// <summary>Gets the line that runs the managed script.</summary>
    public string Line => $". '{Home.PathOf(Script)}'";

    /// <summary>Writes the profile outside the home directory.</summary>
    public ReportedProfileScenario WithRedirected(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Redirected)!);
        File.WriteAllText(Redirected, content);
        return this;
    }

    /// <summary>Writes the profile below the home directory.</summary>
    public ReportedProfileScenario WithProfile(byte[] content)
    {
        _ = Home.WithInstalled(Profile, string.Empty);
        File.WriteAllBytes(Home.PathOf(Profile), content);
        return this;
    }

    /// <summary>Creates the step.</summary>
    /// <param name="reported">The profile that PowerShell names, by default the one below the home directory.</param>
    /// <param name="isInstalled">Whether PowerShell is there.</param>
    /// <param name="isAsked">Whether PowerShell names the profile of this home directory.</param>
    public IConvergenceStep Step(string? reported = null, bool isInstalled = true, bool isAsked = true)
    {
        var program = Home.PathOf("pwsh");
        FakeExecutable.WriteScript(
            program,
            $"case \"$5\" in *CurrentUserCurrentHost*) printf '%b' '{reported ?? Home.PathOf(Profile)}'; exit 0 ;; esac\nexec '{PathExecutableResolver.Default.Find("pwsh")}' \"$@\"\n");
        PowerShellProfile profile = new(new PowerShellProgram(Home.Home) { Executable = isInstalled ? program : null }, _notes.Add) { IsAsked = _ => isAsked };
        HomeDescent script = new(Home.Home, RepositoryPath.Parse(Script), AllowsGroupWrite: true);
        return new PlannedStep(async stop => await profile.Plan(script, Encoding.UTF8.GetBytes(Content), stop));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Home.Dispose();
        _outside.Dispose();
    }

    private sealed class PlannedStep(Func<CancellationToken, Task<IReadOnlyList<PlannedChange?>>> plan) : IConvergenceStep
    {
        public string Name => "powershell-profile";

        public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        {
            var changes = await plan(cancellationToken);
            return StepGuard.Planned([.. changes.OfType<PlannedChange>()]);
        });
    }
}
