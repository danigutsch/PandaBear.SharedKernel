using System.Diagnostics;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>The package tools of a desktop whose lists change when a package is installed. It runs nothing on the test machine.</summary>
internal sealed class FakeDesktopTools : IProcessRunner
{
    private readonly List<string> _commands = [];

    /// <summary>Gets every command line in order.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Gets the names and versions of the installed formulae.</summary>
    public List<string> Formulae { get; } = [];

    /// <summary>Gets or sets whether the Homebrew analytics are on.</summary>
    public bool Analytics { get; set; }

    /// <summary>Gets or sets the installed version of every PowerShell module.</summary>
    public string Module { get; set; } = string.Empty;

    /// <summary>Creates the host for <paramref name="root"/>, on which every program is on <c>PATH</c>.</summary>
    public PackageHost Host(string root, string platform = "osx-arm64", bool isElevated = false) =>
        new(new ExecutableMap(PackagesToolHarness.ResolveAll), this, this, root) { Platform = platform, IsElevated = isElevated };

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        string[] arguments = [.. startInfo.ArgumentList];
        _commands.Add(string.Join(' ', [Path.GetFileName(startInfo.FileName), .. arguments]));
        return Task.FromResult(new ProcessOutput(0, Answer(Path.GetFileName(startInfo.FileName), arguments)));
    }

    private string Answer(string program, string[] arguments)
    {
        switch (program, arguments)
        {
            case ("id", _):
                return "501\n";
            case ("stat", _):
                return string.Concat(arguments.SkipWhile(static argument => argument != "--").Skip(1).Select(static _ => "501\n"));
            case ("brew", ["analytics", "off"]):
                Analytics = false;
                return string.Empty;
            case ("brew", ["analytics"]):
                return Analytics ? "InfluxDB analytics are enabled.\n" : "InfluxDB analytics are disabled.\n";
            case ("brew", ["install", _, var name]):
                Formulae.Add(name + " 1.0");
                return string.Empty;
            case ("brew", ["list", "--versions"]):
                return string.Concat(Formulae.Select(static formula => formula + "\n"));
            case ("brew", ["list", "--formula", ..]):
                return string.Concat(Formulae.Select(static formula => formula.Split(' ')[0] + "\n"));
            case ("pwsh", [.., "[5.7.1,)", _]):
                Module = "5.7.1";
                return string.Empty;
            case ("pwsh", _):
                return Module;
            default:
                return string.Empty;
        }
    }
}
