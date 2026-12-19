namespace Aspire.Hosting.ApplicationModel;

/// <summary>An access token that the running server issues: readers wait until it is issued or setting up the repository failed.</summary>
/// <param name="repository">The name of the repository resource.</param>
internal sealed class ForgejoAccessToken(string repository) : IValueProvider, IManifestExpressionProvider
{
    private volatile TaskCompletionSource<string> _issued = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets the token that was issued, or <see langword="null"/>.</summary>
    internal string? Current => _issued.Task.IsCompletedSuccessfully ? _issued.Task.Result : null;

    /// <inheritdoc />
    public string ValueExpression => $"{{{repository}.token}}";

    /// <inheritdoc />
    public async ValueTask<string?> GetValueAsync(CancellationToken cancellationToken = default) =>
        await _issued.Task.WaitAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The Forgejo repository '{repository}' has no access token. Only a local run issues one, and the log of the repository says why that failed.");

    /// <summary>Gives the token to current and later readers.</summary>
    /// <param name="token">The token.</param>
    internal void Issue(string token) => Complete(token);

    /// <summary>Fails current and later readers, unless a token was issued.</summary>
    internal void Fail()
    {
        if (Current is null)
        {
            Complete(null!);
        }
    }

    private void Complete(string value)
    {
        if (!_issued.TrySetResult(value))
        {
            var replacement = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            replacement.SetResult(value);
            _issued = replacement;
        }
    }
}
