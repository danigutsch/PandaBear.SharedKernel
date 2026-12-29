using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Finds, starts, and ends the process behind a named pipe of Windows.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsPipeProcesses
{
    private const string ProcessVariable = "SHAREDKERNEL_WORKSTATION_PROCESS";

    private const string AskProcess = $$"""
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $process = CimCmdlets\Get-CimInstance -ClassName Win32_Process -Filter ('ProcessId = ' + [uint32]$env:{{ProcessVariable}})
        [Console]::Write([string]$process.ExecutablePath + [char]10 + $process.CommandLine)
        """;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    private static readonly string PowerShell = Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0");

    private readonly BoundedProcessRunner _runner = new(TimeSpan.FromSeconds(30));

    /// <summary>Returns the process that serves a named pipe, or <see langword="null"/> when no pipe has the name.</summary>
    public async Task<PipeOwner?> Owner(string pipe, CancellationToken cancellationToken)
    {
        if (!Directory.EnumerateFiles(@"\\.\pipe\").Any(path => string.Equals(Path.GetFileName(path), pipe, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var stream = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await stream.ConnectAsync(Limit, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is TimeoutException or UnauthorizedAccessException or IOException)
            {
                // WHY: The pipe is there, but does not let the account in, so it is not that of the account.
                return new PipeOwner(0);
            }

            return GetNamedPipeServerProcessId(stream.SafePipeHandle, out var id)
                ? await Describe(checked((int)id), cancellationToken).ConfigureAwait(false)
                : new PipeOwner(0);
        }
    }

    /// <summary>Starts a program that outlives this process.</summary>
    public static void Start(string program, string arguments)
    {
        // WHY: Only the shell starts a program without the inheritable handles of this process. With them, a caller that reads the output of
        // this command would wait until the helper ends.
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Environment.SystemDirectory,
        });
    }

    /// <summary>Ends a process that still is the described one, and waits for its end.</summary>
    /// <exception cref="InvalidOperationException">The process is another one now. It is not stopped.</exception>
    public async Task Stop(PipeOwner owner, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.GetProcessById(owner.Id);

            // WHY: The handle keeps the number, so the process that is described now is also the one that ends.
            _ = process.SafeHandle;
            if (await Describe(owner.Id, cancellationToken).ConfigureAwait(false) != owner)
            {
                throw new InvalidOperationException("The process that serves the pipe changed after it was read, and was not stopped. Run the command again.");
            }

            process.Kill();
            await process.WaitForExitAsync(cancellationToken).WaitAsync(Limit, cancellationToken).ConfigureAwait(false);
        }
        catch (ArgumentException)
        {
            // WHY: No process has the number any more, which is what this method wants.
        }
    }

    private async Task<PipeOwner> Describe(int id, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(Path.Join(PowerShell, "powershell.exe"), "-NoProfile", "-NonInteractive", "-Command", AskProcess);
        startInfo.WorkingDirectory = Environment.SystemDirectory;
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        startInfo.Environment["PSModulePath"] = Path.Join(PowerShell, "Modules");
        startInfo.Environment[ProcessVariable] = id.ToString(CultureInfo.InvariantCulture);
        var answer = await HostProgram.Output(_runner, startInfo, "The question for the process that serves the pipe", cancellationToken).ConfigureAwait(false);
        return answer.Split('\n', 2) is [{ Length: > 0 } program, { Length: > 0 } commandLine] ? new PipeOwner(id, program, commandLine) : new PipeOwner(id);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint id);
}
