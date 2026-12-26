using System.Diagnostics;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>
/// A Linux host whose Nix is absent, or installed without a running daemon and without experimental features. It runs nothing on the test
/// machine.
/// </summary>
/// <param name="installed">Whether Nix is installed.</param>
internal sealed class FakeNixTools(bool installed) : IProcessRunner
{
    private const string PrivateDirectory = "/var/tmp/apt-bootstrap.0123456789";

    private readonly List<string> _commands = [];
    private string _copied = string.Empty;
    private string _digest = string.Empty;
    private string _features = string.Empty;
    private bool _daemon;

    /// <summary>Gets every command line in order, with <c>sudo</c> written first for an elevated one.</summary>
    public IReadOnlyList<string> Commands => _commands;

    /// <summary>Gets or sets what happens while <c>systemctl</c> enables the socket.</summary>
    public Action? DuringEnable { get; set; }

    /// <summary>Gets or sets whether <c>sudo -k</c> fails.</summary>
    public bool KeepsCredentials { get; set; }

    /// <summary>Creates the host for <paramref name="root"/>, on which every program except <c>nix</c> is on <c>PATH</c>.</summary>
    public PackageHost Host(string root, string platform = "linux-x64") => new(
        new ExecutableMap(static name => name == "nix" ? null : "/fake/" + name), this, this, root)
    {
        Platform = platform,
        IsElevated = false,
    };

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        var elevated = startInfo.FileName == "/usr/bin/sudo";
        string[] line = elevated && startInfo.ArgumentList.Count > 1
            ? [.. startInfo.ArgumentList.Skip(3).SkipWhile(static argument => argument.Contains('=', StringComparison.Ordinal))]
            : [startInfo.FileName, .. startInfo.ArgumentList];
        _commands.Add((elevated && line[0] != startInfo.FileName ? "sudo " : string.Empty) + string.Join(' ', line));
        return Task.FromResult(Answer(Path.GetFileName(line[0]), line[1..], elevated));
    }

    private ProcessOutput Answer(string program, string[] arguments, bool elevated)
    {
        switch (program)
        {
            case "stat" when arguments[^1] is "/etc" or "/etc/nix" or "/run/systemd/system"
                || arguments[^1] is "/nix" or "/nix/var" or "/nix/var/nix" or "/nix/var/nix/profiles" && installed:
                return new ProcessOutput(0, "0:41ed\n");
            case "stat" when elevated || arguments[^1] == "/usr/bin/sudo":
                return new ProcessOutput(0, "81a4\n");
            case "stat":
                return new ProcessOutput(1, string.Empty, "stat: cannot statx: No such file or directory");
            case "test":
                return new ProcessOutput(arguments[^1].StartsWith("/nix/", StringComparison.Ordinal) && !installed ? 1 : 0, string.Empty);
            case "sudo" when KeepsCredentials:
                return new ProcessOutput(1, string.Empty, "synthetic failure");
            case "systemctl" when elevated:
                DuringEnable?.Invoke();
                _daemon = true;
                return new ProcessOutput(0, string.Empty);
            case "systemctl":
                return new ProcessOutput(_daemon ? 0 : 1, string.Empty);
            case "nix":
                return new ProcessOutput(0, _features);
            case "mktemp":
                return new ProcessOutput(0, PrivateDirectory + "\n");
            case "cp":
                _copied = File.ReadAllText(arguments[^1]);
                _digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(arguments[^1])));
                return new ProcessOutput(0, string.Empty);
            case "sha256sum":
                return new ProcessOutput(0, $"{_digest}  {arguments[^1]}\n");
            case "dd":
                _features = _copied.Split('=')[1];
                return new ProcessOutput(0, string.Empty);
            case "apt-cache":
                return new ProcessOutput(0, $"Package: {arguments[^1]}\n");
            case "npm":
                return new ProcessOutput(0, "{}");
            default:
                return new ProcessOutput(0, string.Empty);
        }
    }
}
