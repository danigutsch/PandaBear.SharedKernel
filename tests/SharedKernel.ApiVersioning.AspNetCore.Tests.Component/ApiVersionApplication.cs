using Microsoft.AspNetCore.Builder;

namespace SharedKernel.ApiVersioning.AspNetCore.Tests.Component;

/// <summary>Names the starting state of the web application that the API version route tests map endpoints on.</summary>
internal static class ApiVersionApplication
{
    /// <summary>Builds an application with no endpoints mapped.</summary>
    /// <returns>The application.</returns>
    public static WebApplication WithoutEndpoints() => WebApplication.CreateSlimBuilder().Build();
}
