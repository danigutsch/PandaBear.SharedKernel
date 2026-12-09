using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Hosts outbox and transport storage in a uniquely named in-memory database for operator-control tests.</summary>
internal sealed class InMemoryMessagingControlScenario : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    /// <summary>Builds the provider with outbox and transport mappings on one context.</summary>
    public InMemoryMessagingControlScenario()
    {
        var services = new ServiceCollection();
        services.AddIntegrationEventOutbox<MessagingControlDbContext>();
        services.AddIntegrationEventTransportStorage<MessagingControlDbContext>();
        var databaseName = Guid.NewGuid().ToString("N");
        services.AddDbContext<MessagingControlDbContext>(options => options.UseInMemoryDatabase(databaseName));
        provider = services.BuildServiceProvider();
    }

    /// <summary>Stores an outbox row with the given payload after applying any requested transition.</summary>
    /// <param name="payload">The stored payload text, or <see langword="null"/> for none.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="transition">An optional state change applied before saving.</param>
    /// <param name="workflowCorrelationId">The optional workflow identity.</param>
    /// <returns>The stored message.</returns>
    public async Task<IntegrationEventOutboxMessage> SeedOutbox(
        string? payload, CancellationToken ct, Action<IntegrationEventOutboxMessage>? transition = null,
        Guid? workflowCorrelationId = null)
    {
        var message = MessagingControlTestValues.CreateOutbox(payload, MessagingControlTestValues.RecordedAt, workflowCorrelationId);
        transition?.Invoke(message);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MessagingControlDbContext>();
        context.Set<IntegrationEventOutboxMessage>().Add(message);
        await context.SaveChangesAsync(ct);
        return message;
    }

    /// <summary>Stores a transport row for one consumer after applying any requested transition.</summary>
    /// <param name="consumer">The consumer name.</param>
    /// <param name="eventId">The envelope identifier.</param>
    /// <param name="payload">The stored payload text.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="transition">An optional state change applied before saving.</param>
    /// <returns>The stored message.</returns>
    public async Task<IntegrationEventTransportMessage> SeedTransport(
        string consumer, string eventId, string? payload, CancellationToken ct,
        Action<IntegrationEventTransportMessage>? transition = null)
    {
        var envelope = TransportEnvelopeFactory.Create(eventId, payload: payload);
        var message = new IntegrationEventTransportMessage(
            Guid.CreateVersion7(), consumer, envelope, MessagingControlTestValues.RecordedAt);
        transition?.Invoke(message);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MessagingControlDbContext>();
        context.Set<IntegrationEventTransportMessage>().Add(message);
        await context.SaveChangesAsync(ct);
        return message;
    }

    /// <summary>Runs an operation against a fresh context scope.</summary>
    /// <param name="operation">The operation to run.</param>
    /// <typeparam name="TResult">The operation result type.</typeparam>
    /// <returns>The operation result.</returns>
    public async Task<TResult> Run<TResult>(Func<DbContext, Task<TResult>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MessagingControlDbContext>();
        return await operation(context);
    }

    /// <summary>Runs an operation against a fresh context scope and returns the exception it must raise.</summary>
    /// <param name="operation">The operation to run.</param>
    /// <typeparam name="TException">The expected exception type or a base of it.</typeparam>
    /// <returns>The raised exception.</returns>
    public async Task<TException> RunThrows<TException>(Func<DbContext, Task> operation)
        where TException : Exception
    {
        Func<Task> run = async () =>
        {
            await using var scope = provider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<MessagingControlDbContext>();
            await operation(context);
        };
        return await run.ShouldThrowAssignableTo<TException>();
    }

    /// <summary>Reads the stored outbox row without tracking, or <see langword="null"/> when it is absent.</summary>
    /// <param name="eventId">The envelope identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The stored row.</returns>
    public async Task<IntegrationEventOutboxMessage?> FindOutbox(string eventId, CancellationToken ct) => await Run(context =>
        context.Set<IntegrationEventOutboxMessage>().AsNoTracking().SingleOrDefaultAsync(row => row.EventId == eventId, ct));

    /// <summary>Counts the stored transport rows for one envelope identifier across consumers.</summary>
    /// <param name="eventId">The envelope identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of rows.</returns>
    public async Task<int> CountTransport(string eventId, CancellationToken ct) => await Run(context =>
        context.Set<IntegrationEventTransportMessage>().CountAsync(row => row.EventId == eventId, ct));

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await provider.DisposeAsync();
}
