using SharedKernel.Messaging.IntegrationEvents;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A handler that counts its calls and can fail.</summary>
internal sealed class CountingIntegrationEventHandler : IIntegrationEventHandler<ConsumerTestIntegrationEvent>
{
    /// <summary>Gets how many events were handled.</summary>
    public int Handled { get; private set; }

    /// <summary>Gets or sets an exception that <see cref="Handle"/> throws, or <see langword="null"/>.</summary>
    public Exception? FailWith { get; set; }

    /// <inheritdoc />
    public ValueTask Handle(ConsumerTestIntegrationEvent integrationEvent, CancellationToken ct)
    {
        if (FailWith is { } failure)
        {
            throw failure;
        }

        Handled++;

        return ValueTask.CompletedTask;
    }
}
