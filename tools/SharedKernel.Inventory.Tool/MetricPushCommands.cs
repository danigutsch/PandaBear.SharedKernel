using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the commands that write to a metrics store: the run record and the agent usage export.</summary>
internal static class MetricPushCommands
{
    /// <summary>Adds the commands to the existing metrics command.</summary>
    /// <param name="parent">The <c>metrics</c> command.</param>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the default.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for the system clock.</param>
    public static void Add(Command parent, Func<HttpMessageHandler>? openTransport, TimeProvider? clock)
    {
        RecordRunCommandLine.Add(parent, openTransport, clock);
        AgentUsageExportCommandLine.Add(parent, openTransport, clock);
    }
}
