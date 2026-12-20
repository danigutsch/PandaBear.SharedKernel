using SharedKernel.ServiceRecovery.Testing;

namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>Exercises the production recovery command against two independently provisioned site deployments.</summary>
public sealed class SiteRecoveryTests
{
    [Fact]
    public async Task Fences_the_original_service_and_restores_its_private_repository_into_an_independent_cluster()
    {
        // Arrange
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        var ct = timeout.Token;
        if (Environment.GetEnvironmentVariable(SiteRecoveryTrial.ConnectionVariable) is { } borrowed)
        {
            await new SiteRecoveryCommands(borrowed).Exercise(ct);
            return;
        }

        await using var sites = new SiteRecoveryTrial();

        // Act
        await new SiteRecoveryCommands(await sites.Prepare(ct)).Exercise(ct);
    }
}
