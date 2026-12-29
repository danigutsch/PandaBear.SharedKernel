using System.Globalization;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A German Windows host with a dynamic TCP port range for each family of addresses, as <c>netsh</c> prints it.</summary>
internal sealed class DynamicPortsScenario
{
    /// <summary>Creates a host whose ranges start low.</summary>
    public DynamicPortsScenario() => Runner = new ScriptedProcessRunner((startInfo, _, _) =>
    {
        Path.GetFileName(startInfo.FileName).ShouldBe("netsh.exe");
        return Task.FromResult(Answer([.. startInfo.ArgumentList]));
    });

    /// <summary>Gets the first port and the number of ports in use for each family.</summary>
    public Dictionary<string, (int Start, int Count)> Ranges { get; } = new() { ["ipv4"] = (1024, 13977), ["ipv6"] = (1024, 13977) };

    /// <summary>Gets the ranges that are stored for the next start, of which a new Windows has none.</summary>
    public Dictionary<string, (int Start, int Count)> Stored { get; } = [];

    /// <summary>Gets the writes so far.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>Gets or sets whether Windows refuses a write.</summary>
    public bool RefusesWrites { get; set; }

    /// <summary>Gets or sets whether Windows reports success for a write that it does not store for the next start.</summary>
    public bool LosesWrites { get; set; }

    /// <summary>Gets or sets what <c>netsh</c> prints instead of a range.</summary>
    public string? Printed { get; set; }

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Creates the step for the default range of Windows.</summary>
    public DynamicPortsStep Step() => new(new DynamicPortsDeclaration(49152, 16384), Runner);

    private ProcessOutput Answer(string[] arguments) => arguments switch
    {
        ["interface", var family, "show", "dynamicportrange", "protocol=tcp", "store=active"] => new ProcessOutput(0, Printed ?? Table(Ranges[family])),
        ["interface", var family, "show", "dynamicportrange", "protocol=tcp", "store=persistent"] =>
            new ProcessOutput(0, Stored.TryGetValue(family, out var range) ? Table(range) : "\r\n"),
        ["interface", var family, "set", "dynamicportrange", "protocol=tcp", "startport=49152", "numberofports=16384", "store=persistent"] => Write(family),
        _ => throw new InvalidOperationException($"The host got {string.Join(' ', arguments)}."),
    };

    private static string Table((int Start, int Count) range) => string.Create(
        CultureInfo.InvariantCulture,
        $"\r\nProtokoll tcp Dynamischer Portbereich\r\n---------------------------------\r\nStartport       : {range.Start}\r\nAnzahl von Ports : {range.Count}\r\n\r\n");

    private ProcessOutput Write(string family)
    {
        if (RefusesWrites)
        {
            return new ProcessOutput(1, "\r\nZugriff verweigert.\r\n");
        }

        Writes.Add(family);
        Ranges[family] = (49152, 16384);
        if (!LosesWrites)
        {
            Stored[family] = (49152, 16384);
        }

        return new ProcessOutput(0, "OK.\r\n");
    }
}
