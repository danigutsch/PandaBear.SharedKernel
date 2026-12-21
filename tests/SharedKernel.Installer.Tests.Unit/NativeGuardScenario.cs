using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using SharedKernel.Testing;

namespace SharedKernel.Installer.Tests.Unit;

/// <summary>
/// Owns a directory of fake <c>udevadm</c> and <c>mktemp</c> programs plus the start information of the disk guard that the
/// Ubuntu seed runs against them. It runs nothing and checks nothing.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class NativeGuardScenario : IDisposable
{
    private const string Record = "E: SUBSYSTEM=block\nE: DEVTYPE=disk\nE: ID_SERIAL=target\nE: ID_SERIAL_SHORT=target\n\n";

    private readonly TemporaryDirectory _directory = new();

    private NativeGuardScenario(int matchingDisks, bool interrupted)
    {
        var records = string.Concat(Enumerable.Repeat(Record, matchingDisks)) + Record.Replace("DEVTYPE=disk", "DEVTYPE=partition", StringComparison.Ordinal)
            + Record.Replace("ID_SERIAL=target", "ID_SERIAL=target2", StringComparison.Ordinal).Replace("ID_SERIAL_SHORT=target", "ID_SERIAL_SHORT=target2", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(_directory.Path, "records"), records);
        FakeExecutable.WriteScript(Path.Combine(_directory.Path, "udevadm"), "if [ \"$1\" = settle ]; then exit 0; fi\ncat records\nexit " + (interrupted ? "1" : "0"));
        FakeExecutable.WriteScript(Path.Combine(_directory.Path, "mktemp"), "printf '%s\\n' \"$PWD/snapshot\"");
        var seed = UbuntuAutoinstall.Render(InstallerSeeds.UbuntuTemplate, new("target", "host", "guest", InstallerSeeds.Key), new("target", "unlock", "hash"));
        var entry = seed.Value.Split('\n').First(static line => line.TrimStart().StartsWith("- [", StringComparison.Ordinal));
        using var arguments = JsonDocument.Parse(entry[(entry.IndexOf('[', StringComparison.Ordinal))..]);
        var argv = arguments.RootElement.EnumerateArray().Select(static scalar => scalar.GetString()!).ToArray();
        Start = new ProcessStartInfo(argv[0]) { WorkingDirectory = _directory.Path };
        Start.Environment["PATH"] = _directory.Path + ":/usr/bin:/bin";
        foreach (var argument in argv.Skip(1))
        {
            Start.ArgumentList.Add(argument);
        }
    }

    /// <summary>Gets the start information of the guard command taken from the rendered seed.</summary>
    public ProcessStartInfo Start { get; }

    /// <summary>Gets the path where the guard's temporary snapshot would be left.</summary>
    public string SnapshotPath => Path.Combine(_directory.Path, "snapshot");

    /// <summary>Creates a guard for disk <c>target</c> that sees the given disks.</summary>
    /// <param name="matchingDisks">How many whole disks named <c>target</c> the fake <c>udevadm</c> lists next to one partition and one other disk.</param>
    /// <param name="interrupted">Whether the fake <c>udevadm</c> exits with an error after listing.</param>
    /// <returns>The scenario.</returns>
    public static NativeGuardScenario Seeing(int matchingDisks, bool interrupted = false) => new(matchingDisks, interrupted);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
