using System.Diagnostics;
using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>How a <see cref="WorkstationHost"/> reaches the parts of the real host that a test replaces.</summary>
internal static class HostAccess
{
    /// <summary>Checks that a guest accepts a connection through a network interface.</summary>
    /// <exception cref="InvalidOperationException">The address is not valid.</exception>
    /// <exception cref="IOException">The guest does not answer.</exception>
    public static async Task ProbeGuest(string device, string address, int port, CancellationToken cancellationToken)
    {
        var connection = GuestConnection.Parse(device, address, port.ToString(CultureInfo.InvariantCulture))
            ?? throw new InvalidOperationException("The address of the guest is not valid.");
        using var socket = await connection.Open(GuestInterfaces.Addresses, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a program with content on its standard input. What the program may take and print is limited.</summary>
    public static async Task<ProcessOutput> SendInput(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        const int MaxOutput = 64 * 1024;
        var output = await new BoundedProcessRunner(TimeSpan.FromMinutes(1)).Capture(startInfo, input, MaxOutput, MaxOutput, cancellationToken).ConfigureAwait(false);
        return new ProcessOutput(output.ExitCode, string.Empty, output.StandardError);
    }
}
