using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Owns the scratch directory of one publication and publishes a site description through the entry point.</summary>
internal sealed class SitePublishScenario : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    /// <summary>Gets the scratch directory that holds the site files a test writes.</summary>
    public string Root => _root.Path;

    /// <summary>Gets the directory the publication writes to.</summary>
    public string Output => Path.Join(Root, "published");

    /// <summary>Gets the path of an installed sample site description or of a file beside it.</summary>
    /// <param name="relativePath">The path below the installed <c>Sites</c> directory.</param>
    public static string Sample(string relativePath) => Path.Join(AppContext.BaseDirectory, "Sites", relativePath);

    /// <summary>Writes a site description into the scratch directory.</summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="contents">The description.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The path of the file.</returns>
    public async Task<string> WriteSite(string fileName, string contents, CancellationToken ct)
    {
        var path = Path.Join(Root, fileName);
        await File.WriteAllTextAsync(path, contents, ct);
        return path;
    }

    /// <summary>Copies the reviewed identity blueprint beside a site description in the scratch directory.</summary>
    public void CopyIdentityBlueprint()
    {
        var directory = Directory.CreateDirectory(Path.Join(Root, "authentik"));
        File.Copy(Sample(Path.Join("authentik", "lab-identity.yaml")), Path.Join(directory.FullName, "lab-identity.yaml"));
    }

    /// <summary>Publishes one host of a site description into <see cref="Output"/>.</summary>
    /// <param name="site">The path of the site description.</param>
    /// <param name="host">The host to publish.</param>
    public async Task<PublishRun> Publish(string site, string host)
    {
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", Output, "--site", site, "--site-host", host]);
        return new PublishRun(exit, Output);
    }

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();
}
