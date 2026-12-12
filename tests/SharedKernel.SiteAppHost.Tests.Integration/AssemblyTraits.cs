using SharedKernel.Testing;

[assembly: Trait(TestTraitNames.ScopeName, "integration")]
[assembly: Trait(TestTraitNames.HostName, "aspire")]
[assembly: Trait(TestTraitNames.CapabilityName, "SyncthingConvergence")]
[assembly: AssemblyFixture(typeof(SharedKernel.SiteAppHost.Tests.Integration.SyncthingFixture))]
