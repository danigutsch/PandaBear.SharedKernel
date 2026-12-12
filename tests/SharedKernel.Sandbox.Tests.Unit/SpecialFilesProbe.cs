using System.Diagnostics;

namespace SharedKernel.Sandbox.Tests.Unit;

/// <summary>Tells tests whether a FIFO can be created, and creates one.</summary>
internal static class SpecialFilesProbe
{
    /// <summary>The skip reason of a test that needs a FIFO.</summary>
    public const string FifoUnavailableReason = "A FIFO cannot be created here.";

    private const string Mkfifo = "/usr/bin/mkfifo";

    /// <summary>Gets a value indicating whether <c>mkfifo</c> exists on a Unix system.</summary>
    public static bool CanCreateFifo => !OperatingSystem.IsWindows() && File.Exists(Mkfifo);

    /// <summary>Creates a FIFO at <paramref name="path"/> and waits for <c>mkfifo</c> to finish.</summary>
    public static async Task CreateFifo(string path, CancellationToken cancellationToken)
    {
        using var process = Process.Start(new ProcessStartInfo(Mkfifo) { ArgumentList = { path }, UseShellExecute = false }) ?? throw new InvalidOperationException("mkfifo did not start.");
        await process.WaitForExitAsync(cancellationToken);
    }
}
