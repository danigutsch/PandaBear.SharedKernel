namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Opens a registry token reader over a fake registry and disposes what it opened.</summary>
internal sealed class RegistryTokenHarness : IDisposable
{
    private static readonly Uri Origin = new("https://registry.example.test");

    private readonly HttpMessageHandler handler;
    private readonly HttpClient http;
    private readonly RegistryToken token;

    /// <summary>Initializes a new instance of the <see cref="RegistryTokenHarness"/> class.</summary>
    /// <param name="registry">The fake registry that answers.</param>
    /// <param name="deadline">The deadline of each request, or five seconds.</param>
    internal RegistryTokenHarness(FakeRegistry registry, TimeSpan? deadline = null)
    {
        handler = registry.Open();
        http = new HttpClient(handler, disposeHandler: false);
        token = new RegistryToken(new(http, deadline ?? TimeSpan.FromSeconds(5)));
    }

    /// <summary>Reads the token for a pull of <paramref name="path"/>.</summary>
    /// <param name="path">The repository path.</param>
    internal async Task<(string? Value, RegistryAnswer? Answer)> Read(string path = "team/web")
        => await token.Read(Origin, path, TestContext.Current.CancellationToken);

    /// <inheritdoc/>
    public void Dispose()
    {
        http.Dispose();
        handler.Dispose();
    }
}
