using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Branding;
using SharedKernel.Branding.EntityFrameworkCore;
using SharedKernel.Branding.Projection;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>PostgreSQL tests of the revisioned Branding source store, its logos and its projection store.</summary>
/// <param name="fixture">Shared PostgreSQL fixture that supplies the isolated database.</param>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.BrandingCapability)]
public sealed class PostgreSqlBrandingStoreTests(PostgreSqlFixture fixture) : IAsyncLifetime
{
    private PostgreSqlBrandingScenario? scenario;

    private PostgreSqlBrandingScenario Scenario => scenario ?? throw new InvalidOperationException("Test scenario is not initialized.");

    /// <summary>Creates the isolated Branding scenario.</summary>
    /// <returns>A task that completes when the scenario exists.</returns>
    public async ValueTask InitializeAsync() => scenario = await PostgreSqlBrandingScenario.Create(fixture, TestContext.Current.CancellationToken);

    /// <summary>Releases the scenario.</summary>
    /// <returns>A task that completes when the scenario is released.</returns>
    public async ValueTask DisposeAsync()
    {
        if (scenario is not null)
        {
            await scenario.DisposeAsync();
        }
    }


    [Fact]
    public async Task Bootstrap_starts_revision_one_once_and_enqueues_the_event()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();

        // Act
        var first = await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var second = await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);

        // Assert
        (first, second).ShouldBe((true, false));
        var snapshot = await scope.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>().GetCurrent(TestContext.Current.CancellationToken);
        snapshot.ShouldNotBeNull().SourceRevision.ShouldBe(1);
        var observed1 = await Scenario.Scalar<long>("""SELECT count(*) FROM branding."BrandingSettingsRevisions" """, TestContext.Current.CancellationToken);
        observed1.ShouldBe(1);
        var observed2 = await Scenario.Scalar<long>("SELECT count(*) FROM branding.outbox_messages", TestContext.Current.CancellationToken);
        observed2.ShouldBe(1);
    }

    [Fact]
    public async Task SaveIfMatch_writes_a_revision_when_the_precondition_holds_and_nothing_otherwise()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();
        await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var store = scope.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();

        // Act
        var refused = await store.SaveIfMatch(PostgreSqlBrandingScenario.Settings("Refused"), static _ => false, TestContext.Current.CancellationToken);
        var saved = await store.SaveIfMatch(PostgreSqlBrandingScenario.Settings("Saved"), static current => current?.SourceRevision == 1, TestContext.Current.CancellationToken);

        // Assert
        refused.ShouldBeNull();
        saved.ShouldNotBeNull().SourceRevision.ShouldBe(2);
        saved.Settings.BrandName.ShouldBe("Saved");
    }

    [Fact]
    public async Task SaveIfMatch_fails_a_writer_that_lost_the_race_with_a_conflict()
    {
        // Arrange
        await using var first = Scenario.CreateScope();
        await using var second = Scenario.CreateScope();
        await first.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var firstStore = first.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();
        var secondStore = second.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();
        var staleRead = await secondStore.GetCurrent(TestContext.Current.CancellationToken);
        await firstStore.SaveIfMatch(PostgreSqlBrandingScenario.Settings("Winner"), static _ => true, TestContext.Current.CancellationToken);

        // Act, Assert
        await ShouldAssertionExtensions.ShouldThrow<BrandingRevisionConflictException>(async () => await secondStore.SaveIfMatch(PostgreSqlBrandingScenario.Settings("Loser"), _ => staleRead?.SourceRevision == 1, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReplaceLogoIfMatch_stores_the_logo_once_and_the_event_carries_its_bytes()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();
        await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var store = scope.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();
        var logo = BrandingLogo.FromEncodedBytes(new byte[] { 1, 2, 3, 4 });

        // Act
        var withLogo = await store.ReplaceLogoIfMatch(logo, static _ => true, TestContext.Current.CancellationToken);
        var again = await store.ReplaceLogoIfMatch(logo, static _ => true, TestContext.Current.CancellationToken);
        var restored = await store.GetLogo(logo.Sha256, TestContext.Current.CancellationToken);

        // Assert
        withLogo.ShouldNotBeNull().Settings.LogoUri.ShouldBe(BrandingLogoPath.For(logo.Sha256));
        again.ShouldNotBeNull().SourceRevision.ShouldBe(withLogo.SourceRevision);
        restored.ShouldNotBeNull().Content.ToArray().ShouldBe(logo.Content.ToArray());
        var observed3 = await Scenario.Scalar<long>("""SELECT count(*) FROM branding."BrandingLogos" """, TestContext.Current.CancellationToken);
        observed3.ShouldBe(1);
    }

    [Fact]
    public async Task ReplaceLogoIfMatch_clears_the_logo_with_a_new_revision()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();
        await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var store = scope.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();
        await store.ReplaceLogoIfMatch(BrandingLogo.FromEncodedBytes(new byte[] { 9, 9 }), static _ => true, TestContext.Current.CancellationToken);

        // Act
        var cleared = await store.ReplaceLogoIfMatch(null, static _ => true, TestContext.Current.CancellationToken);

        // Assert
        cleared.ShouldNotBeNull().Settings.LogoUri.ShouldBeNull();
        cleared.SourceRevision.ShouldBe(3);
    }

    [Fact]
    public async Task RotateEpoch_restarts_the_revision_in_a_new_epoch_and_audits_the_recovery()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();
        await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var revisions = scope.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();
        var before = await revisions.GetCurrent(TestContext.Current.CancellationToken);

        // Act
        var publication = await scope.ServiceProvider.GetRequiredService<IBrandingSourceRecovery>()
            .RotateEpoch("restore", "INC-1", "operator", TestContext.Current.CancellationToken);

        // Assert
        publication.SourceEpoch.ShouldNotBe(before!.SourceEpoch);
        publication.SourceRevision.ShouldBe(1);
        var observed4 = await Scenario.Scalar<long>("""SELECT count(*) FROM branding."BrandingRecoveryAudits" """, TestContext.Current.CancellationToken);
        observed4.ShouldBe(1);
    }

    [Fact]
    public async Task Reclamation_deletes_only_old_logos_that_no_revision_references()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();
        await scope.ServiceProvider.BootstrapBrandingRevisions<BrandingTestDbContext>(TestContext.Current.CancellationToken);
        var store = scope.ServiceProvider.GetRequiredService<IBrandingSettingsRevisionStore>();
        var used = BrandingLogo.FromEncodedBytes(new byte[] { 5, 5 });
        await store.ReplaceLogoIfMatch(used, static _ => true, TestContext.Current.CancellationToken);
        var sql = new BrandingLogoSql(PostgreSqlBrandingScenario.StoreOptions());
        var context = scope.ServiceProvider.GetRequiredService<BrandingTestDbContext>();
        var orphan = BrandingLogo.FromEncodedBytes(new byte[] { 6, 6 });
        await sql.InsertOrReuse(context, orphan, DateTimeOffset.UnixEpoch, TestContext.Current.CancellationToken);

        // Act
        var deleted = await sql.Reclaim(context, TimeProvider.System.GetUtcNow(), 10, TestContext.Current.CancellationToken);

        // Assert
        deleted.ShouldBe(1);
        var observed5 = await store.GetLogo(used.Sha256, TestContext.Current.CancellationToken);
        observed5.ShouldNotBeNull();
        var observed6 = await store.GetLogo(orphan.Sha256, TestContext.Current.CancellationToken);
        observed6.ShouldBeNull();
    }

    [Fact]
    public async Task ProjectionStore_round_trips_state_recovery_inbox_and_audit()
    {
        // Arrange
        await using var scope = Scenario.CreateScope();
        var projection = scope.ServiceProvider.GetRequiredService<IBrandingProjectionStore>();
        var logo = BrandingLogo.FromEncodedBytes(new byte[] { 7, 7 });
        var state = new BrandingProjectionState(
            Guid.CreateVersion7(), 4, "Brand", "#112233", "#445566", "#FFFFFF", "#000000", "Georgia", "system-ui",
            new Uri(BrandingLogoPath.For(logo.Sha256), UriKind.Relative),
            new BrandingProjectionLogo(logo.Sha256, logo.ContentType, logo.Content));
        var eventId = Guid.CreateVersion7();

        // Act
        projection.Replace(state);
        projection.SetRecovery(BrandingProjectionRecovery.Start("lost", DateTimeOffset.UnixEpoch));
        projection.Record(new BrandingInboxEntry(eventId, state.SourceEpoch, 4, BrandingInboxOutcome.Applied, null, DateTimeOffset.UnixEpoch));
        projection.AppendAudit(new BrandingRecoveryAuditEntry(
            Guid.CreateVersion7(), BrandingRecoveryAuditKind.EpochTransition, state.SourceEpoch, 4, Guid.CreateVersion7(), 1, eventId,
            "reason", "INC", "operator", DateTimeOffset.UnixEpoch));
        await projection.Save(TestContext.Current.CancellationToken);
        await using var verify = Scenario.CreateScope();
        var reader = verify.ServiceProvider.GetRequiredService<IBrandingProjectionStore>();

        // Assert
        var observed7 = await reader.GetCurrent(TestContext.Current.CancellationToken);
        observed7.ShouldBe(state);
        var recovery = await reader.GetRecovery(TestContext.Current.CancellationToken);
        recovery.IsReady.ShouldBeFalse();
        var observed8 = await reader.WasProcessed(eventId, TestContext.Current.CancellationToken);
        observed8.ShouldBeTrue();
        var observed9 = await reader.IsRetiredEpoch(state.SourceEpoch, TestContext.Current.CancellationToken);
        observed9.ShouldBeTrue();
    }
}
