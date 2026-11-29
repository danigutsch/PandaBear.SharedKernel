using System.Runtime.CompilerServices;
using Aspire.Hosting.Testing;
using SharedKernel.IntegrationTesting;
using SharedKernel.Redis.Testing;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>Gives the assembly's tests one Redis server and creates the Aspire builder in this test project's assembly.</summary>
public sealed class RedisServerFixture : RedisTestServerFixture
{
    /// <summary>Creates the Aspire testing builder from this assembly, never inlined so that Aspire finds this assembly's DCP metadata on the call stack.</summary>
    // Aspire locates generated DCP metadata by walking the synchronous builder-creation stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected override IDistributedApplicationTestingBuilder CreateBuilder() => AspireTestApplication.CreateBuilder();
}
