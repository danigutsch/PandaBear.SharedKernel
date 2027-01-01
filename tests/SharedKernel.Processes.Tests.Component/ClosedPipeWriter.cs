using System.IO.Pipes;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Processes.Tests.Component;

/// <summary>Writes to a pipe without a reader, which raises the broken pipe signal in this process.</summary>
internal sealed class ClosedPipeWriter : IDisposable
{
    private readonly AnonymousPipeServerStream _pipe = new(PipeDirection.Out);
    private readonly FileStream _writes;
    private volatile bool _stopped;

    /// <summary>Closes the reading end.</summary>
    public ClosedPipeWriter()
    {
        _pipe.DisposeLocalCopyOfClientHandle();

        // WHY: A pipe stream stops writing after the first failure. A file stream without a buffer asks the system each time.
        _writes = new FileStream(new SafeFileHandle(_pipe.SafePipeHandle.DangerousGetHandle(), ownsHandle: false), FileAccess.Write, bufferSize: 0);
    }

    /// <summary>Writes on another thread until <see cref="Stop"/> and returns how many writes failed.</summary>
    public async Task<int> WriteUntilStopped(CancellationToken ct) => await Task.Run(
        () =>
        {
            var failures = 0;
            while (!_stopped && !ct.IsCancellationRequested)
            {
                try
                {
                    _writes.WriteByte(0);
                }
                catch (IOException)
                {
                    failures++;
                }
            }

            return failures;
        },
        ct);

    /// <summary>Ends the writes.</summary>
    public void Stop() => _stopped = true;

    /// <inheritdoc />
    public void Dispose()
    {
        _writes.Dispose();
        _pipe.Dispose();
    }
}
