using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The outside world that the OpenCloud commands use: HTTP transport, environment secrets, executables and child processes.</summary>
/// <param name="openTransport">Opens the transport of one command, or <see langword="null"/> for a direct, non-redirecting one.</param>
/// <param name="readSecret">Reads an environment variable, or <see langword="null"/> for the process environment.</param>
/// <param name="executables">Finds a command by name, or <see langword="null"/> to search the path.</param>
/// <param name="processes">Runs a declared switch command, or <see langword="null"/> for a bounded local runner.</param>
internal sealed class OpenCloudHost(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null, IExecutableResolver? executables = null, IProcessRunner? processes = null)
{
    /// <summary>Opens a transport that sends credentials only to the declared origin and follows no redirect.</summary>
    internal HttpMessageHandler Transport() => (openTransport ?? DnsRecordOperator.Transport)();

    /// <summary>Reads the secret that an environment reference names.</summary>
    internal string? Secret(string reference) => (readSecret ?? Environment.GetEnvironmentVariable)(reference);

    /// <summary>Resolves the declared switch commands, or returns <see langword="null"/> when one cannot be found.</summary>
    internal OpenCloudSwitchRunner? Switches(OpenCloudSwitch plan, string withheldVariable)
        => OpenCloudSwitchRunner.Create(plan, withheldVariable, executables ?? PathExecutableResolver.Default, processes ?? new BoundedProcessRunner(TimeSpan.FromMinutes(10)));

    /// <summary>Reports a refusal on the error stream.</summary>
    internal static async Task Refuse(InvocationConfiguration io, string message, CancellationToken ct)
        => await io.Error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);

    /// <summary>Reports a result on the output stream.</summary>
    internal static async Task Report(InvocationConfiguration io, string message, CancellationToken ct)
        => await io.Output.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
}
