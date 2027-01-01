namespace SharedKernel.Versioning.Tests.Component;

/// <summary>
/// Standard input that cancels the invocation and then fails, as a process that Ctrl+C also stops can fail before the
/// invocation observes its token.
/// </summary>
internal sealed class CancelingTextReader(CancellationTokenSource cancellation, Exception failure) : TextReader
{
    public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
    {
        await cancellation.CancelAsync();
        throw failure;
    }
}
