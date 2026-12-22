namespace SharedKernel.DevContainers.Tests.Unit;

/// <summary>Owns the temporary directory and scripted archive downloads for one Dev Container CLI bootstrap.</summary>
internal sealed class DevcontainerCliBootstrapRun : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Runs the bootstrap against the given Node.js and CLI archives in the temporary directory.</summary>
    /// <param name="node">The Node.js archive the scripted download returns first.</param>
    /// <param name="cli">The Dev Container CLI archive the scripted download returns second.</param>
    public async Task Bootstrap(byte[] node, byte[] cli)
    {
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(DevcontainerCliArchive.Response(node));
        handler.Enqueue(DevcontainerCliArchive.Response(cli));
        using var httpClient = new HttpClient(handler);
        await DevcontainerCliBootstrap.Ensure(_directory.Path, DevcontainerCliArchive.Pins(node, cli), httpClient, TestContext.Current.CancellationToken);
    }

    /// <summary>Asserts that the bootstrap left no file in the temporary directory.</summary>
    public void ShouldHaveLeftNoFiles() =>
        Directory.EnumerateFiles(_directory.Path, "*", SearchOption.AllDirectories).ShouldBeEmpty();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
