using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// A desktop that declares setup commands. The programs are files that only the account can change, because the setup examines the real
/// file, and the fake host answers for them.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class SetupCommandScenario : IDisposable
{
    /// <summary>What the setup lists while the toolchain is absent.</summary>
    public const string InstallToolchain = "run the setup command toolchain: ~/.bootstrap/tool-init -y --profile minimal";

    private const string Toolchain = """
        {"name":"toolchain","phase":"beforePackages","unless":{"program":"~/.tool/bin/tool","arguments":["--version"],"outputStartsWith":"tool "},
        "run":{"program":"~/.bootstrap/tool-init","arguments":["-y","--profile","minimal"]}}
        """;

    private readonly HomebrewPrefix _prefix = new("brew");

    private SetupCommandScenario(Func<HomebrewPrefix, string> commands, string packages, string brew = "")
    {
        Desktop = new DesktopScenario(packages, $"{_prefix.Section.Replace("\"}", $"\"{brew}}}", StringComparison.Ordinal)},\"setup\":{{\"commands\":[{commands(_prefix)}]}}");
        Desktop.InstallHomebrew(_prefix.Path, _prefix.Path);
        Tool = Path.Combine(Desktop.Home, ".tool", "bin", "tool");
        ToolInstaller = Path.Combine(Desktop.Home, ".bootstrap", "tool-init");
        Machine = _prefix.Program("vm");
    }

    /// <summary>Gets the desktop.</summary>
    public DesktopScenario Desktop { get; }

    /// <summary>Gets the path of the program that the toolchain provides.</summary>
    public string Tool { get; }

    /// <summary>Gets the path of the program that installs the toolchain.</summary>
    public string ToolInstaller { get; }

    /// <summary>Gets the path of the program that manages virtual machines, below the Homebrew prefix.</summary>
    public string Machine { get; }

    /// <summary>Gets the Homebrew prefix.</summary>
    public string Prefix => _prefix.Path;

    /// <summary>Gets the names of the virtual machines.</summary>
    public List<string> Machines { get; } = [];

    /// <summary>Gets the runs of the declared programs in order, by file name.</summary>
    public string[] Started =>
    [
        .. Desktop.Host.Runs.Where(run => Desktop.Host.Programs.ContainsKey(run.FileName)).Select(static run => string.Join(' ', [Path.GetFileName(run.FileName), .. run.ArgumentList])),
    ];

    /// <summary>Creates a desktop with an installer that provides a toolchain below the home directory, which is absent.</summary>
    public static SetupCommandScenario WithToolchain(string packages = "{}")
    {
        SetupCommandScenario scenario = new(static _ => Toolchain, packages);
        scenario.Provide(scenario.ToolInstaller, _ =>
        {
            scenario.ProvideTool();
            return new ProcessOutput(0, "installer progress");
        });
        return scenario;
    }

    /// <summary>Creates a desktop on which Homebrew installs the program that creates a virtual machine when none is listed.</summary>
    public static SetupCommandScenario WithMachine()
    {
        SetupCommandScenario scenario = new(CreateMachine, """{"brew":["vm"]}""");
        scenario.Desktop.Host.Installing = scenario.ProvideMachineProgram;
        return scenario;
    }

    /// <summary>Creates the desktop of <see cref="WithMachine"/> with the program installed in a prefix that the excluded account <c>example-service</c> owns.</summary>
    public static SetupCommandScenario WithMachineOfExcludedAccount()
    {
        SetupCommandScenario scenario = new(CreateMachine, """{"brew":["vm"]}""", ",\"excludedOwner\":\"example-service\"");
        scenario.Desktop.Host.AccountIds["example-service"] = "502";
        scenario.Desktop.Host.Owners[scenario.Prefix] = "502";
        scenario.Desktop.Host.Owners[scenario._prefix.Program("brew")] = "502";
        scenario.ProvideMachineProgram();
        return scenario;
    }

    /// <summary>Creates a desktop with one command below the home directory: <c>~/check</c> with <paramref name="condition"/>, then <c>~/create</c>.</summary>
    public static SetupCommandScenario WithCondition(string condition)
    {
        SetupCommandScenario scenario = new(_ => Command("state", condition), "{}");
        scenario.Provide(scenario.InHome("create"), static _ => new ProcessOutput(0, string.Empty));
        return scenario;
    }

    /// <summary>Creates a desktop with two commands that have the same condition, which either of them establishes.</summary>
    public static SetupCommandScenario WithSharedCondition()
    {
        SetupCommandScenario scenario = new(static _ => Command("first", string.Empty) + "," + Command("second", string.Empty), "{}");
        scenario.Provide(scenario.InHome("create"), _ =>
        {
            scenario.Provide(scenario.InHome("check"), static _ => new ProcessOutput(0, string.Empty));
            return new ProcessOutput(0, string.Empty);
        });
        return scenario;
    }

    /// <summary>Creates a desktop without Homebrew, on which a setup command installs it with the forbidden formula <c>telnet</c>.</summary>
    public static SetupCommandScenario WithHomebrewInstaller()
    {
        SetupCommandScenario scenario = new(static _ => Command("homebrew", string.Empty), """{"brew":["example-tool"]}""", ",\"forbidden\":[\"telnet\"]");
        var brew = scenario._prefix.Program("brew");
        scenario.Desktop.Host.Owners.Remove(scenario.Prefix);
        scenario.Desktop.Host.Owners.Remove(brew);
        scenario.Provide(scenario.InHome("create"), _ =>
        {
            scenario.Desktop.InstallHomebrew(scenario.Prefix, scenario.Prefix);
            scenario.Desktop.Host.Formulae.Add("telnet");
            scenario.Provide(scenario.InHome("check"), static _ => new ProcessOutput(0, string.Empty));
            return new ProcessOutput(0, string.Empty);
        });
        return scenario;
    }

    /// <summary>Gives the host a <c>sudo</c> that can elevate, and makes the program at <paramref name="path"/> leave credentials in it.</summary>
    public void CacheCredentialsWith(string path)
    {
        Desktop.Host.Owners["/usr/bin/sudo"] = "89ed";
        var run = Desktop.Host.Programs[path];
        Desktop.Host.Programs[path] = arguments =>
        {
            Desktop.Host.CacheCredentials();
            return run(arguments);
        };
    }

    /// <summary>Returns the path of a file in the home directory.</summary>
    public string InHome(string name) => Path.Combine(Desktop.Home, name);

    /// <summary>Writes a program that only the account can change, and what it does.</summary>
    public void Provide(string path, Func<string[], ProcessOutput> run)
    {
        FakeExecutable.WriteScript(path, "exit 1\n");
        Desktop.Host.Programs[path] = run;
    }

    /// <summary>Installs the toolchain.</summary>
    public void ProvideTool() => Provide(Tool, static _ => new ProcessOutput(0, "tool 1.2.3\n"));

    /// <summary>Installs the program that manages virtual machines.</summary>
    public void ProvideMachineProgram() => Provide(Machine, arguments =>
    {
        if (arguments[0] == "list")
        {
            return new ProcessOutput(0, string.Concat(Machines.Select(static name => name + "\n")));
        }

        Machines.Add("default");
        return new ProcessOutput(0, "machine progress");
    });

    /// <inheritdoc />
    public void Dispose()
    {
        Desktop.Dispose();
        _prefix.Dispose();
    }

    private static string CreateMachine(HomebrewPrefix prefix) => $$$"""
        {"name":"machine","phase":"afterPackages","unless":{"program":"{{{prefix.Program("vm")}}}","arguments":["list","--quiet"],"hasOutput":true},
        "run":{"program":"{{{prefix.Program("vm")}}}","arguments":["init","--now"]}}
        """;

    private static string Command(string name, string condition) =>
        $$$"""{"name":"{{{name}}}","phase":"beforePackages","unless":{"program":"~/check"{{{condition}}}},"run":{"program":"~/create"}}""";
}
