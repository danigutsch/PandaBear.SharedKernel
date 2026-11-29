[assembly: TestScope(TestScope.Integration)]
[assembly: TestHost(TestHost.Aspire)]
[assembly: AssemblyFixture(typeof(SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration.RedisServerFixture))]
