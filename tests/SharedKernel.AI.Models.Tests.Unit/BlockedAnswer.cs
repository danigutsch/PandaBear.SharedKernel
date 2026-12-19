namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>An answer that arrives when a test says so.</summary>
/// <param name="response">The answer.</param>
internal sealed class BlockedAnswer(HttpResponseMessage response) : IDisposable
{
    private readonly TaskCompletionSource<HttpResponseMessage> _arrival = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets the answer, once it arrived.</summary>
    internal Task<HttpResponseMessage> Response => _arrival.Task;

    /// <summary>Lets the answer arrive.</summary>
    internal void Release() => _arrival.SetResult(response);

    /// <inheritdoc />
    public void Dispose() => response.Dispose();
}
