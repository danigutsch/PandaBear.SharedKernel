namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An HTTP handler whose every request fails with the supplied exception.</summary>
/// <param name="failure">The exception thrown for each request.</param>
internal sealed class ThrowingHandler(Exception failure) : HttpMessageHandler
{
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromException<HttpResponseMessage>(failure);
}
