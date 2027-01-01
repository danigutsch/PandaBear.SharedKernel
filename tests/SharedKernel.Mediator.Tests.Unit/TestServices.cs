using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>Builds the service containers that the tests of this project start from.</summary>
internal static class TestServices
{
    /// <summary>Builds a container whose sender records its scope in <paramref name="probe"/>.</summary>
    public static ServiceProvider WithProbeSender(ScopeProbe probe) =>
        new ServiceCollection().AddSingleton(probe).AddScoped<ISender, ProbeSender>().BuildServiceProvider();
}
