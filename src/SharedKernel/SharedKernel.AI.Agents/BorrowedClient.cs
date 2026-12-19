using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents;

/// <summary>Uses the model of the caller: it is not disposed, and the traces around it do not see why it failed.</summary>
/// <param name="model">The model.</param>
/// <param name="progress">The session.</param>
internal sealed class BorrowedClient(IChatClient model, SessionProgress progress) : IChatClient
{
    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await progress.Guard(async () => await model.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always, because a session needs whole answers.</exception>
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("A session needs whole answers.");

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null) => model.GetService(serviceType, serviceKey);

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
