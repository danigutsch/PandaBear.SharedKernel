using System.Diagnostics;
using System.Text.Json.Nodes;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// An in-memory macOS, Linux, or Windows desktop behind a process runner: accounts and owners, Homebrew, WinGet, cargo, and the
/// PowerShell modules. A program changes the host only as its real counterpart would, and nothing on the test machine.
/// </summary>
internal sealed class FakeDesktop : IProcessRunner
{
    private readonly List<string> _commands = [];
    private readonly List<ProcessStartInfo> _runs = [];

    /// <summary>Gets every command line in order.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Gets the start information of every run.</summary>
    public IReadOnlyList<ProcessStartInfo> Runs => _runs;

    /// <summary>Gets the command lines that change the host.</summary>
    public IReadOnlyList<string> Writes => [.. _commands.Where(static command =>
        command.Contains(" install ", StringComparison.Ordinal) && !command.EndsWith("--list", StringComparison.Ordinal)
        || command.Contains("analytics off", StringComparison.Ordinal)
        || command.Contains("cargo-binstall", StringComparison.Ordinal)
        || command.Contains("Install-PSResource", StringComparison.Ordinal))];

    /// <summary>Gets or sets the text that a failing command line contains.</summary>
    public string? Failing { get; set; }

    /// <summary>Gets or sets the user ID of the current account.</summary>
    public string Account { get; set; } = "501";

    /// <summary>Gets the user ID of the owner of each existing path.</summary>
    public Dictionary<string, string> Owners { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the formulae that were installed on request.</summary>
    public SortedSet<string> Formulae { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the formulae that were installed as dependencies.</summary>
    public SortedSet<string> Dependencies { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the installed casks.</summary>
    public SortedSet<string> Casks { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets what <c>brew analytics</c> prints.</summary>
    public string Analytics { get; set; } = "InfluxDB analytics are disabled.\n";

    /// <summary>Gets or sets whether <c>brew analytics off</c> has an effect.</summary>
    public bool KeepsAnalytics { get; set; }

    /// <summary>Gets the identifiers that WinGet lists as installed.</summary>
    public List<string> Winget { get; } = [];

    /// <summary>Gets or sets what replaces the document that <c>winget export</c> writes.</summary>
    public string? WingetExport { get; set; }

    /// <summary>Gets what <c>Get-Module</c> prints for a module.</summary>
    public Dictionary<string, string> Modules { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the installed crates.</summary>
    public SortedSet<string> Crates { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _runs.Add(startInfo);
        string[] arguments = [.. startInfo.ArgumentList];
        var command = string.Join(' ', [startInfo.FileName, .. arguments]);
        _commands.Add(command);
        return Task.FromResult(Failing is not null && command.Contains(Failing, StringComparison.Ordinal)
            ? new ProcessOutput(1, string.Empty, "synthetic failure")
            : Answer(Path.GetFileName(startInfo.FileName), arguments));
    }

    private static ProcessOutput Lines(IEnumerable<string> lines) => new(0, string.Concat(lines.Select(static line => line + "\n")));

    private ProcessOutput Answer(string program, string[] arguments) => program switch
    {
        "id" => Lines([Account]),
        "stat" => Stat(arguments),
        "brew" => Brew(arguments),
        "winget" => WinGet(arguments),
        "pwsh" => PowerShell(arguments),
        "cargo" => Lines(Crates.Select(static crate => crate + ":")),
        "cargo-binstall" => Added(Crates, arguments[^1].Replace("@", " v", StringComparison.Ordinal)),
        _ => throw new InvalidOperationException($"The host has no program {program}."),
    };

    private static ProcessOutput Added(ICollection<string> installed, string name)
    {
        installed.Add(name);
        return Lines([]);
    }

    private ProcessOutput Stat(string[] arguments)
    {
        var paths = arguments.SkipWhile(static argument => argument != "--").Skip(1).ToArray();
        return paths.All(Owners.ContainsKey)
            ? Lines(paths.Select(path => Owners[path]))
            : new ProcessOutput(1, string.Empty, "No such file or directory");
    }

    private ProcessOutput Brew(string[] arguments)
    {
        switch (arguments)
        {
            case ["list", "--versions"]:
                return Lines(Formulae.Concat(Dependencies).Concat(Casks).Select(static name => name + " 1.0"));
            case ["list", "--formula", "-1"]:
                return Lines(Formulae.Concat(Dependencies));
            case ["list", "--formula", "--installed-on-request", "-1"]:
                return Lines(Formulae);
            case ["list", "--cask", "-1"]:
                return Lines(Casks);
            case ["install", "--formula", var name]:
                return Added(Formulae, name);
            case ["install", "--cask", var name]:
                return Added(Casks, name);
            case ["analytics", "off"]:
                Analytics = KeepsAnalytics ? Analytics : "InfluxDB analytics are disabled.\n";
                return Lines([]);
            case ["analytics"]:
                return new ProcessOutput(0, Analytics);
            default:
                throw new InvalidOperationException($"brew has no command {string.Join(' ', arguments)}.");
        }
    }

    private ProcessOutput WinGet(string[] arguments)
    {
        if (arguments[0] == "install")
        {
            return Added(Winget, arguments[Array.IndexOf(arguments, "--id") + 1]);
        }

        var packages = new JsonArray([.. Winget.Select(static id => new JsonObject { ["PackageIdentifier"] = id })]);
        File.WriteAllText(arguments[Array.IndexOf(arguments, "--output") + 1], WingetExport ?? $$"""
            {"$schema":"https://aka.ms/winget-packages.schema.2.0.json","CreationDate":"2026-01-01T00:00:00.000-00:00","WinGetVersion":"1.12.0",
            "Sources":[{"Packages":{{packages.ToJsonString()}},"SourceDetails":{"Argument":"https://cdn.winget.microsoft.com/cache",
            "Identifier":"Microsoft.Winget.Source_8wekyb3d8bbwe","Name":"winget","Type":"Microsoft.PreIndexed.Package"} }]}
            """);
        return Lines([]);
    }

    private ProcessOutput PowerShell(string[] arguments)
    {
        var values = arguments[(Array.IndexOf(arguments, "-CommandWithArgs") + 2)..];
        if (values.Length == 1)
        {
            return Lines([Modules.GetValueOrDefault(values[0], string.Empty)]);
        }

        Modules[values[0]] = values[1].Trim('[', ')', ',');
        return Lines([]);
    }
}
