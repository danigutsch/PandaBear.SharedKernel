using SharedKernel.ObjectStorage;

namespace SharedKernel.Testing.ObjectStorage.Tests.Unit;

/// <summary>A store under contract test together with a way to see what it holds.</summary>
/// <param name="Store">The store.</param>
/// <param name="StoredBytes">Reads the bytes held under a key without going through the store; <see langword="null" /> when nothing is stored.</param>
public sealed record StoreUnderTest(IObjectStore Store, Func<string, byte[]?> StoredBytes);
