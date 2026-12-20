using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration;

/// <summary>Checks an authenticated Git blob after restart, backup and recovery into a fresh service.</summary>
public sealed class ForgejoRecoveryTests
{
    [Fact]
    public async Task Repository_content_survives_restart_and_a_restore_into_an_independent_service()
    {
        // Arrange
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(8));

        // Act
        var ct = timeout.Token;

        // Assert
        if (Environment.GetEnvironmentVariable(ForgejoRecovery.ConnectionVariable) is { } borrowed)
        {
            await ForgejoRecovery.Verify(borrowed, ct);
            return;
        }

        var builder = AspireTestApplication.CreateBuilder();
        await using var fixture = new ForgejoRecovery();
        await fixture.Prepare(ct);
        fixture.Topology.Add(builder, builder.AddPostgres("postgres"));
        await using var application = await AspireTestApplication.Start(builder, ["original", "restored-db"], TimeSpan.FromMinutes(4), ct);

        var handover = await fixture.Restore(application, ct);
        await ForgejoRecovery.Verify(handover, ct);
    }
}
