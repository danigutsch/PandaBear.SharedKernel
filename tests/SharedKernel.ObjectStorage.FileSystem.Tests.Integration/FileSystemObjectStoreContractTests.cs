using SharedKernel.Testing.ObjectStorage.Tests.Unit;

namespace SharedKernel.ObjectStorage.FileSystem.Tests.Integration;

/// <summary>Runs the object-store write contract against the filesystem store.</summary>
public sealed class FileSystemObjectStoreContractTests : ObjectStoreContractTests, IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <summary>Creates the store over an empty directory for one test.</summary>
    public FileSystemObjectStoreContractTests() => Subject = new StoreUnderTest(
        VenueObjectStore.Create(directory.Path),
        key => Path.Combine(directory.Path, key) is var path && File.Exists(path) ? File.ReadAllBytes(path) : null);

    /// <inheritdoc />
    protected override StoreUnderTest Subject { get; }

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();
}
