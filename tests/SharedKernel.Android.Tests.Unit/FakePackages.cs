using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>The package manager of a phone, which answers in the words of Android.</summary>
internal sealed class FakePackages
{
    private const string GuardStart = "set -eu\nIFS= read -r expected\nIFS= read -r package\n[ \"$(getprop ro.serialno)\" = \"$expected\" ] || exit 75\n";

    /// <summary>Gets the preinstalled packages with whether they are installed for the user and their mode.</summary>
    public Dictionary<string, (bool IsInstalled, int Mode)> System { get; } = [];

    /// <summary>Gets the packages that the user installed.</summary>
    public HashSet<string> Installed { get; } = [];

    /// <summary>Gets the packages that Android protects.</summary>
    public HashSet<string> Protected { get; } = [];

    /// <summary>Gets the commands that changed a package.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Gets or sets the number of changes whose answer is lost after the phone made them.</summary>
    public int LostAnswers { get; set; }

    /// <summary>Gets or sets a value indicating whether the phone refuses every change.</summary>
    public bool RefusesChanges { get; set; }

    /// <summary>Gets or sets the serial that the phone now reports.</summary>
    public string Hardware { get; set; } = FakePhone.Hardware;

    /// <summary>Gets or sets the answer to <c>dumpsys package</c>, or <see langword="null"/> for the state of the package.</summary>
    public string? Dump { get; set; }

    /// <summary>Answers a guarded package command, or returns <see langword="null"/> for another script.</summary>
    public CapturedProcessOutput? Answer(string script, string input)
    {
        if (!script.StartsWith(GuardStart, StringComparison.Ordinal))
        {
            return null;
        }

        var lines = input.Split('\n');
        return lines[0] == Hardware ? Command(script[GuardStart.Length..].Split(' '), lines[1]) : Text(string.Empty, 75);
    }

    private static CapturedProcessOutput Text(string output, int exitCode = 0) => new(exitCode, Encoding.UTF8.GetBytes(output), string.Empty);

    private static CapturedProcessOutput List(IEnumerable<string> packages) => Text(string.Concat(packages.Select(static package => $"package:{package}\n")));

    private CapturedProcessOutput Command(string[] words, string package) => words switch
    {
        ["pm", "list", "packages", "-s", "-u", ..] => List(System.Keys),
        ["pm", "list", "packages", "-e", ..] => List(System.Where(static entry => entry.Value is { IsInstalled: true, Mode: < 2 }).Select(static entry => entry.Key).Concat(Installed)),
        ["pm", "list", "packages", ..] => List(System.Where(static entry => entry.Value.IsInstalled).Select(static entry => entry.Key).Concat(Installed)),
        ["dumpsys", ..] => Text(Dump ?? $"Hidden system packages:\n  Package [{package}] (0):\n    User 0: installed=true enabled=4\nPackages:\n  Package [{package}] (1):\n    User 0: ceDataInode=1 installed=true enabled={System[package].Mode} instant=false\n"),
        _ => Change(words, package),
    };

    private CapturedProcessOutput Change(string[] words, string package)
    {
        if (RefusesChanges)
        {
            return Text("Failure [REFUSED]\n", 1);
        }

        var action = words[0] == "cmd" ? words[2] : words[1];
        Changes.Add($"{action} {package}");
        var (answer, state) = action switch
        {
            "uninstall" when !System[package].IsInstalled => ("Failure [not installed for 0]", System[package]),
            "uninstall" when Protected.Contains(package) => ("Failure [DELETE_FAILED_INTERNAL_ERROR]", System[package]),
            "uninstall" => ("Success", (false, System[package].Mode)),
            "disable-user" => ($"Package {package} new state: disabled-user", (true, 3)),
            "install-existing" => ($"Package {package} installed for user: 0", (true, 0)),
            "enable" => ($"Package {package} new state: enabled", (true, 1)),
            _ => ($"Package {package} new state: default", (true, 0)),
        };
        System[package] = state;
        return LostAnswers-- > 0 ? Text("connection lost\n", 1) : Text(answer + "\n", answer.StartsWith("Failure", StringComparison.Ordinal) ? 1 : 0);
    }
}
