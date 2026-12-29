using System.IO.Pipes;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Serves a named pipe of its own once with a fixed answer, whatever the request is.</summary>
internal sealed class EngineDouble : IAsyncDisposable
{
    private readonly NamedPipeServerStream _server;

    /// <summary>Creates the pipe and starts to wait for a client.</summary>
    /// <param name="answer">The bytes of the answer, as ASCII.</param>
    public EngineDouble(string answer)
    {
        _server = new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        Request = Serve(answer);
    }

    /// <summary>Gets the name of the pipe, which is short because a name is a path of limited length on Unix.</summary>
    public string Name { get; } = FreeName();

    /// <summary>Gets the request after the answer.</summary>
    public Task<string> Request { get; }

    /// <summary>Returns a name that no pipe has.</summary>
    public static string FreeName() => $"sk-{Guid.NewGuid():N}"[..16];

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    private async Task<string> Serve(string answer)
    {
        await _server.WaitForConnectionAsync(TestContext.Current.CancellationToken);
        var buffer = new byte[4096];
        var length = await _server.ReadAsync(buffer, TestContext.Current.CancellationToken);
        await _server.WriteAsync(Encoding.ASCII.GetBytes(answer), TestContext.Current.CancellationToken);
        await _server.FlushAsync(TestContext.Current.CancellationToken);
        _server.Disconnect();
        return Encoding.ASCII.GetString(buffer, 0, length);
    }
}
