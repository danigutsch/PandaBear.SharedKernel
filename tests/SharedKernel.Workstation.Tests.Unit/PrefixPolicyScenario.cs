using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A German Windows host with a prefix policy table, which behaves as <c>netsh</c> and a restart do.</summary>
internal sealed class PrefixPolicyScenario
{
    /// <summary>The row of the step.</summary>
    public const string Own = "60 4 ::ffff:127.0.0.0/104";

    private const string Headings = "Der Status (aktiv/dauerhaft) wird abgefragt...\r\n\r\nVorrang/Rang  Label  Präfix\r\n----------  -----  --------------------------------\r\n";

    /// <summary>Creates a host with the rows of a new Windows.</summary>
    public PrefixPolicyScenario()
    {
        Runner = new ScriptedProcessRunner(async (startInfo, _, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await Task.FromResult(Answer(startInfo));
        });
    }

    /// <summary>Gets the rows of a new Windows.</summary>
    public static string[] Defaults { get; } =
    [
        "50 0 ::1/128", "40 1 ::/0", "35 4 ::ffff:0:0/96", "30 2 2002::/16", "5 5 2001::/32", "3 13 fc00::/7", "1 12 3ffe::/16", "1 11 fec0::/10", "1 3 ::/96",
    ];

    /// <summary>Gets the rows of a new Windows and the row of the step, in ordinal order.</summary>
    public static string[] Complete { get; } = [.. Defaults.Append(Own).Order(StringComparer.Ordinal)];

    /// <summary>Gets the rows in use.</summary>
    public List<string> Active { get; } = [.. Defaults];

    /// <summary>Gets the rows for the next restart.</summary>
    public List<string> Persistent { get; } = [];

    /// <summary>Gets the writes so far.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>Gets or sets how many writes succeed before Windows refuses one.</summary>
    public int AllowedWrites { get; set; } = int.MaxValue;

    /// <summary>Gets or sets whether Windows reports success for a write that it does not keep in the persistent table.</summary>
    public bool LosesPersistentWrites { get; set; }

    /// <summary>Gets or sets what happens after each write.</summary>
    public Action AfterWrite { get; set; } = static () => { };

    /// <summary>Gets the runner of the host.</summary>
    public ScriptedProcessRunner Runner { get; }

    /// <summary>Creates the step for this host.</summary>
    public LoopbackOrderStep Step() => new(new LoopbackOrderDeclaration(true), Runner);

    /// <summary>Restarts the host, after which only the persistent rows are in use when there are any.</summary>
    public void Restart()
    {
        string[] rows = Persistent.Count == 0 ? Defaults : [.. Persistent];
        Active.Clear();
        Active.AddRange(rows);
    }

    private static string Prefix(string row) => row.Split(' ')[2];

    private static void Put(List<string> table, string row)
    {
        table.RemoveAll(other => Prefix(other) == Prefix(row));
        table.Add(row);
    }

    private static string Row(string row) => string.Create(CultureInfo.InvariantCulture, $"{row.Split(' ')[0],10}  {row.Split(' ')[1],5}  {Prefix(row)}\r\n");

    private ProcessOutput Answer(ProcessStartInfo startInfo)
    {
        string[] arguments = [.. startInfo.ArgumentList];
        Path.GetFileName(startInfo.FileName).ShouldBe("netsh.exe");
        return arguments switch
        {
            ["interface", "ipv6", "show", "prefixpolicies", "store=active"] => new ProcessOutput(0, Headings + string.Concat(Active.Select(Row))),
            ["interface", "ipv6", "show", "prefixpolicies", "store=persistent"] => new ProcessOutput(0, Headings + string.Concat(Persistent.Select(Row))),
            ["interface", "ipv6", var action, "prefixpolicy", var prefix, var precedence, var label, var store] =>
                Write(action, $"{precedence} {label} {prefix}", store == "store=persistent"),
            _ => throw new InvalidOperationException($"The host got {string.Join(' ', arguments)}."),
        };
    }

    private ProcessOutput Write(string action, string row, bool isPersistent)
    {
        // WHY: Windows refuses to add a row that is there, and to set one that is not.
        if (Writes.Count >= AllowedWrites || Active.Exists(other => Prefix(other) == Prefix(row)) != (action == "set"))
        {
            return new ProcessOutput(1, "\r\nZugriff verweigert.\r\n");
        }

        Writes.Add($"{action} {row} {(isPersistent ? "persistent" : "active")}");
        Put(Active, row);
        if (isPersistent && !LosesPersistentWrites)
        {
            Put(Persistent, row);
        }

        AfterWrite();
        return new ProcessOutput(0, "OK.\r\n");
    }
}
