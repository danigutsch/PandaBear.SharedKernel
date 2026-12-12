[assembly: TestScope(TestScope.Integration)]
[assembly: Trait(SharedKernel.EventSourcing.Npgsql.Tests.Integration.TestTraits.ComponentName, SharedKernel.EventSourcing.Npgsql.Tests.Integration.TestTraits.PostgreSqlEventSourcingComponent)]
[assembly: TestHost(TestHost.Aspire)]
[assembly: AssemblyFixture(typeof(SharedKernel.EventSourcing.Npgsql.Tests.Integration.PostgreSqlTestServerFixture))]
