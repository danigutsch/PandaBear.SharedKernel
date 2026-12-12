namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>Verifies that every store operation is the implementer's own, so no store inherits a default that throws.</summary>
public sealed class IdempotencyStoreContractTests
{
    [Fact]
    public void Retention_store_declares_every_purge_without_a_default_implementation()
    {
        // Act
        var defaulted = typeof(IIdempotencyRetentionStore).GetMethods().Where(method => !method.IsAbstract).Select(method => method.Name);

        // Assert
        defaulted.ShouldBeEmpty();
    }

    [Fact]
    public void Store_declares_every_operation_without_a_default_implementation()
    {
        // Act
        var defaulted = typeof(IIdempotencyStore).GetMethods().Where(method => !method.IsAbstract).Select(method => method.Name);

        // Assert
        defaulted.ShouldBeEmpty();
    }
}
