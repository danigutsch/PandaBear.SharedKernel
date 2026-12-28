using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A host with <c>ip</c>, <c>nmcli</c>, and a delivered prefix, whose programs answer as <see cref="LanRouteHost"/>.</summary>
[SupportedOSPlatform("linux")]
internal sealed class LanRouteScenario : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    /// <summary>Creates a host that needs the rule.</summary>
    public LanRouteScenario()
    {
        File.SetUnixFileMode(_root.Path, HomeFileModes.OwnerOnlyDirectory);
        Runner = ScriptedProcessRunner.Answering(Answer);
        Write("usr/sbin/ip", string.Empty);
        Write("usr/bin/nmcli", string.Empty);
        Write("lan/prefix", LanRouteHost.Prefix);
    }

    /// <summary>Gets the programs of the host.</summary>
    public LanRouteHost Host { get; } = new();

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Gets the path of the file with the prefix.</summary>
    public string PrefixFile => Path.Join(_root.Path, "lan/prefix");

    /// <summary>Creates the step for this host.</summary>
    public LanRouteStep Step() => new(
        new LanRouteDeclaration("lan/prefix", 77, "overlay0", 5000), _root.Path, Runner, new SudoProcessRunner(Runner))
    {
        SystemRoot = _root.Path,
    };

    /// <summary>Writes a private file below the root.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Join(_root.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!, HomeFileModes.OwnerOnlyDirectory);
        File.WriteAllText(file, content);
        File.SetUnixFileMode(file, HomeFileModes.OwnerOnly);
    }

    /// <summary>Moves the host to a local network and delivers its prefix.</summary>
    public void Deliver(string network)
    {
        Host.Network = network;
        Write("lan/prefix", network);
    }

    /// <summary>Removes a file below the root.</summary>
    public void Remove(string path) => File.Delete(Path.Join(_root.Path, path));

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run) => run.FileName == "/usr/bin/sudo"
        ? Host.Answer(string.Join(' ', run.Arguments.SkipWhile(static argument => argument != "LC_ALL=C").Skip(1)), isElevated: true)
        : Host.Answer($"{run.FileName} {string.Join(' ', run.Arguments)}", isElevated: false);
}
