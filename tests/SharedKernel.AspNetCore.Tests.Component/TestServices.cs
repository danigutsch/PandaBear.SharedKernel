using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Builds the service containers that the tests of this project start from.</summary>
internal static class TestServices
{
    /// <summary>Builds the services that write a problem details response.</summary>
    public static ServiceProvider WithProblemDetails() => new ServiceCollection().AddOptions().AddProblemDetails().BuildServiceProvider();
}
