using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Stands in for the declared switch commands: <c>apply on|off</c> stores a value and <c>restart</c> makes the fake OpenCloud use it.</summary>
/// <param name="server">The service whose impersonation switch the commands move.</param>
internal sealed class FakeSwitch(FakeOpenCloud server) : IProcessRunner, IExecutableResolver
{
    private bool stored;

    /// <summary>Gets the steps that ran, as their argument text.</summary>
    internal List<string> Steps { get; } = [];

    /// <summary>Gets the start information of every command that ran.</summary>
    internal List<ProcessStartInfo> Starts { get; } = [];

    /// <summary>Gets the steps that exit with a failure, named as <c>apply on</c>, <c>apply off</c>, <c>restart on</c> or <c>restart off</c>.</summary>
    internal HashSet<string> Failures { get; } = [];

    /// <summary>Gets the steps, named like <see cref="Failures"/>, whose process cannot start.</summary>
    internal HashSet<string> Crashes { get; } = [];

    /// <inheritdoc />
    public string? Find(string command) => command == "switchctl" ? "/fake/bin/switchctl" : null;

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        var step = string.Join(' ', startInfo.ArgumentList);
        Steps.Add(step);
        Starts.Add(startInfo);
        var named = step == "restart" ? $"restart {(stored ? "on" : "off")}" : step;
        if (Crashes.Contains(named))
        {
            throw new InvalidOperationException("private start failure");
        }

        if (Failures.Contains(named))
        {
            return Task.FromResult(new ProcessOutput(1, "private output", "private error"));
        }

        if (step.StartsWith("apply ", StringComparison.Ordinal))
        {
            stored = step == "apply on";
        }
        else
        {
            server.Impersonation = stored;
        }

        return Task.FromResult(new ProcessOutput(0, "private output"));
    }
}
