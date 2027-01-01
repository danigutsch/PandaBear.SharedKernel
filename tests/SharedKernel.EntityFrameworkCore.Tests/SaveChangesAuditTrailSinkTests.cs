using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.AuditTrail;
using static SharedKernel.EntityFrameworkCore.Tests.AuditTrailSinkTestTypes;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Tests that the save-changes audit sink stages entries only on the context whose save is running.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class SaveChangesAuditTrailSinkTests
{
    [Fact]
    public async Task An_entry_joins_the_save_of_the_current_context()
    {
        // Arrange
        await using var context = AuditContext.Create();
        var sink = new SaveChangesAuditTrailSink<AuditContext, AuditEntry>();
        var entry = new AuditEntry();

        // Act
        using (CurrentSaveChangesDbContext.Enter(context))
        {
            await sink.Append(entry, CancellationToken.None);
        }

        // Assert
        context.Entry(entry).State.ShouldBe(EntityState.Added);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var stored = await context.Entries.SingleAsync(TestContext.Current.CancellationToken);
        stored.Id.ShouldBe(entry.Id);
    }

    [Fact]
    public async Task An_entry_outside_a_save_is_rejected()
    {
        // Arrange
        var sink = new SaveChangesAuditTrailSink<AuditContext, AuditEntry>();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<Task>)(async () =>
            await sink.Append(new AuditEntry(), CancellationToken.None).AsTask()));

        // Assert
        exception.Message.ShouldBe("AuditEntry audit entries can only be appended while an AuditContext is saving changes.");
    }

    [Fact]
    public async Task An_entry_during_the_save_of_another_context_is_rejected_and_not_staged()
    {
        // Arrange
        await using var other = OtherContext.Create();
        var sink = new SaveChangesAuditTrailSink<AuditContext, AuditEntry>();
        var entry = new AuditEntry();

        // Act
        Exception? exception;
        using (CurrentSaveChangesDbContext.Enter(other))
        {
            exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<Task>)(async () =>
                await sink.Append(entry, CancellationToken.None).AsTask()));
        }

        // Assert
        exception.Message.ShouldContain("AuditContext", StringComparison.Ordinal);
        other.ChangeTracker.Entries().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cancelled_append_stages_nothing()
    {
        // Arrange
        await using var context = AuditContext.Create();
        var sink = new SaveChangesAuditTrailSink<AuditContext, AuditEntry>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        using (CurrentSaveChangesDbContext.Enter(context))
        {
            await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>((Func<Task>)(async () =>
                await sink.Append(new AuditEntry(), cancellation.Token).AsTask()));
        }

        // Assert
        context.ChangeTracker.Entries().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_null_entry_is_rejected()
    {
        // Arrange
        var sink = new SaveChangesAuditTrailSink<AuditContext, AuditEntry>();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<Task>)(async () =>
            await sink.Append(null!, CancellationToken.None).AsTask()));

        // Assert
        exception.ParamName.ShouldBe("entry");
    }

    [Fact]
    public async Task A_derived_sink_runs_its_hook_after_the_entry_joined_the_save()
    {
        // Arrange
        await using var context = AuditContext.Create();
        var sink = new StampingSink();
        var entry = new AuditEntry();

        // Act
        using (CurrentSaveChangesDbContext.Enter(context))
        {
            await sink.Append(entry, CancellationToken.None);
        }

        // Assert
        entry.Stamp.ShouldBe(nameof(EntityState.Added));
    }

    [Fact]
    public void Registration_adds_one_singleton_sink_per_entry_type_and_keeps_an_existing_one()
    {
        // Arrange
        var services = new ServiceCollection();
        var custom = new ServiceCollection();
        custom.AddSingleton<IAuditTrailSink<AuditEntry>, StampingSink>();

        // Act
        services.AddSaveChangesAuditTrailSink<AuditContext, AuditEntry>();
        services.AddSaveChangesAuditTrailSink<AuditContext, AuditEntry>();
        custom.AddSaveChangesAuditTrailSink<AuditContext, AuditEntry>();

        // Assert
        var descriptor = services.ShouldHaveSingleItem();
        descriptor.ServiceType.ShouldBe(typeof(IAuditTrailSink<AuditEntry>));
        descriptor.ImplementationType.ShouldBe(typeof(SaveChangesAuditTrailSink<AuditContext, AuditEntry>));
        descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
        custom.ShouldHaveSingleItem().ImplementationType.ShouldBe(typeof(StampingSink));
    }
}
