[assembly: TestScope(TestScope.Integration)]
[assembly: Trait(SharedKernel.ChangeSignals.Npgsql.Tests.Integration.TestTraits.ComponentName, SharedKernel.ChangeSignals.Npgsql.Tests.Integration.TestTraits.PostgreSqlChangeSignalsComponent)]
[assembly: TestHost(TestHost.Aspire)]
[assembly: AssemblyFixture(typeof(SharedKernel.ChangeSignals.Npgsql.Tests.Integration.PostgreSqlTestServerFixture))]
