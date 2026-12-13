namespace SharedKernel.Testing.ObjectStorage.Tests.Unit;

/// <summary>Runs the object-store write contract against the in-memory store.</summary>
public sealed class InMemoryObjectStoreContractTests : ObjectStoreContractTests
{
    /// <summary>Creates the store for one test.</summary>
    public InMemoryObjectStoreContractTests()
    {
        var store = new InMemoryObjectStore();
        Subject = new StoreUnderTest(store, key => store.FindObject(key)?.Content.ToArray());
    }

    /// <inheritdoc />
    protected override StoreUnderTest Subject { get; }
}
