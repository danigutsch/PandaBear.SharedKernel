using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.EventSourcing.Tests.Unit;

/// <summary>Builds the service containers that the tests of this project start from.</summary>
internal static class TestServices
{
    /// <summary>Builds a container that owns a meter factory.</summary>
    public static ServiceProvider WithMetrics() => new ServiceCollection().AddMetrics().BuildServiceProvider();
}
