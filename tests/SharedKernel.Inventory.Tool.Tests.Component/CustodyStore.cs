using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A synthetic site store in a temporary directory, with fake sops and git, and the run scope that a credentials document opens.</summary>
internal sealed class CustodyStore : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes the store with an identity that the fake sops accepts.</summary>
    internal CustodyStore()
    {
        Identity = Path.Join(directory.Path, "identity.txt");
        Sops = new FakeSopsTool(Identity);
        Tools = new SiteStoreTools(() => Sops, () => Path.Join(Path.GetTempPath(), "fake-git"), Git);
    }

    /// <summary>Gets the store's directory.</summary>
    internal string Root => directory.Path;

    /// <summary>Gets the path of the identity file that the fake sops accepts.</summary>
    internal string Identity { get; }

    /// <summary>Gets the fake sops.</summary>
    internal FakeSopsTool Sops { get; }

    /// <summary>Gets the fake git.</summary>
    internal FakeGitRunner Git { get; } = new();

    /// <summary>Gets the programs the store runs.</summary>
    internal SiteStoreTools Tools { get; }

    /// <summary>Writes a file under the store.</summary>
    internal void Write(string relative, string content)
    {
        var path = Path.Join(directory.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Writes the credentials document and returns the custody it describes; the caller enters it.</summary>
    internal async Task<SiteCustody> Prepare(string credentials = "version: 1\n", bool withIdentity = true)
    {
        Write("credentials.yml", credentials);
        var token = TestContext.Current.CancellationToken;
        var map = await CredentialMap.Read(Path.Join(directory.Path, "credentials.yml"), token);
        var store = new SiteStore(directory.Path, withIdentity ? AgeIdentityRef.Create(Identity).Value : null, Tools);
        return new SiteCustody(map, store, token);
    }

    /// <summary>Removes the temporary files.</summary>
    public void Dispose() => directory.Dispose();
}
