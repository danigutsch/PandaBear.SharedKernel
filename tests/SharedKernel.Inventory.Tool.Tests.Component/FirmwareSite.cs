using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a synthetic firmware roster and runs <c>firmware status</c> over it.</summary>
internal static class FirmwareSite
{
    /// <summary>The date that the synthetic readings are counted to.</summary>
    internal const string Today = "2026-08-31";

    /// <summary>Creates a roster.</summary>
    /// <param name="devices">The devices, each as a flow mapping.</param>
    internal static string Roster(params string[] devices) => "version: 1\nstaleAfterDays: 90\ndevices:\n" + string.Concat(devices.Select(static d => $"  - {d}\n"));

    /// <summary>Creates a device that has a reader.</summary>
    /// <param name="name">The device name.</param>
    /// <param name="running">The running version as <c>{version, readOn, readBy}</c> flow text, or an empty text for none.</param>
    /// <param name="latest">The latest known version as flow text, or an empty text for none.</param>
    /// <param name="what">The part whose firmware this is.</param>
    internal static string Device(string name, string running, string latest = "", string what = "mainboard")
        => $"{{device: {name}, what: {what}, updatePath: human, reader: dmidecode{(running.Length == 0 ? ", neverReadBecause: no reader yet" : ", running: " + running)}{(latest.Length == 0 ? string.Empty : ", latestKnown: " + latest)}}}";

    /// <summary>Creates a reading.</summary>
    /// <param name="version">The version.</param>
    /// <param name="readOn">The date.</param>
    internal static string Reading(string version, string readOn = Today) => $"{{version: \"{version}\", readOn: \"{readOn}\", readBy: lane}}";

    /// <summary>Runs <c>firmware status</c>.</summary>
    /// <param name="document">The roster text.</param>
    /// <param name="args">More options.</param>
    internal static async Task<(int ExitCode, string Output, string Error)> Run(string document, params string[] args)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "roster.yml");
        await File.WriteAllTextAsync(path, document, TestContext.Current.CancellationToken);
        var run = await InventoryCommandHarness.Invoke(["firmware", "status", "--site", path, .. args]);
        run.Output.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        run.Error.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return run;
    }

    /// <summary>Runs <c>firmware status</c> with a clock that reads the given moment.</summary>
    /// <param name="document">The roster text.</param>
    /// <param name="now">The moment of the clock.</param>
    internal static async Task<(int ExitCode, string Output, string Error)> RunAt(string document, DateTimeOffset now)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "roster.yml");
        await File.WriteAllTextAsync(path, document, TestContext.Current.CancellationToken);
        var root = new RootCommand { FirmwareCommandLine.Create(new FirmwareOperator(new FixedTimeProvider(now))) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exit = await root.Parse(["firmware", "status", "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }
}
