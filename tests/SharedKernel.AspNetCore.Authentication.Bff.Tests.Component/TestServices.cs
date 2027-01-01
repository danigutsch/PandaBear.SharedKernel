using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>Builds the service containers that the tests of this project start from.</summary>
internal static class TestServices
{
    /// <summary>Builds the container of an application that registers nothing.</summary>
    public static ServiceProvider WithoutRegistrations() => new ServiceCollection().BuildServiceProvider();
}
