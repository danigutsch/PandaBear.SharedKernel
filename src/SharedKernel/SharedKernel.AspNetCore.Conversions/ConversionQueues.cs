using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// The queues of every target. The targets are created on first use, after the host checked the settings at start, and each event is
/// put on the queue of every target that may receive it, so one target's full queue never holds back another.
/// </summary>
internal sealed class ConversionQueues(IEnumerable<ConversionTargetRegistration> registrations, IServiceProvider services, IOptions<ConversionOptions> options, ConversionMetrics metrics)
{
    private readonly Lazy<IReadOnlyList<ConversionTargetQueue>> _all = new(() => Create(registrations, services, options.Value.QueueCapacity, metrics));

    /// <summary>Gets the queue of every target.</summary>
    /// <exception cref="InvalidOperationException">A target has a blank name, or two targets have the same name.</exception>
    public IReadOnlyList<ConversionTargetQueue> All => _all.Value;

    /// <summary>Closes every queue.</summary>
    public void Close()
    {
        foreach (var queue in All)
        {
            queue.Close();
        }
    }

    private static ConversionTargetQueue[] Create(IEnumerable<ConversionTargetRegistration> registrations, IServiceProvider services, int capacity, ConversionMetrics metrics)
    {
        var queues = registrations.Select(registration => new ConversionTargetQueue(registration.Create(services), capacity, metrics)).ToArray();
        if (queues.FirstOrDefault(static queue => string.IsNullOrWhiteSpace(queue.Name)) is { } unnamed)
        {
            throw new InvalidOperationException($"The conversion target {unnamed.Target.GetType().Name} has a blank name; give every target a name.");
        }

        if (queues.GroupBy(static queue => queue.Name, StringComparer.Ordinal).FirstOrDefault(static names => names.Count() > 1) is { } duplicate)
        {
            throw new InvalidOperationException($"Two conversion targets are named {duplicate.Key}; give every target a name of its own.");
        }

        return queues;
    }
}
