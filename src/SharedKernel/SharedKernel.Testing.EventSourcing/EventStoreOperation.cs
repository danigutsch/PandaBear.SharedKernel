namespace SharedKernel.Testing.EventSourcing;

/// <summary>Names an operation of <see cref="SharedKernel.EventSourcing.IEventStore" /> that a test double can record or fail.</summary>
public enum EventStoreOperation
{
    /// <summary>Either <c>Append</c> overload.</summary>
    Append = 0,

    /// <summary><c>Load</c>.</summary>
    Load = 1,

    /// <summary><c>LoadAfter</c>.</summary>
    LoadAfter = 2,
}
