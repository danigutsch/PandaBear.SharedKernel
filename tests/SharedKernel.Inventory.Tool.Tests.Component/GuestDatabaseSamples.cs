using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Provides the synthetic native database and its approved password for the credential checks.</summary>
internal static class GuestDatabaseSamples
{
    /// <summary>The approved password; no transcript may contain it.</summary>
    internal const string Approved = "approved-database-password";

    /// <summary>Gets the standalone database of the synthetic site.</summary>
    internal static PostgresService Database() => ServiceArtifactFixture.Site().Services.OfType<PostgresService>().Single();

    /// <summary>Resolves the approved password of <paramref name="database"/>.</summary>
    /// <param name="database">The database.</param>
    internal static async Task<ServicePasswords> Passwords(PostgresService database)
        => (await ServicePasswords.Read([database], (_, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf(System.Text.Encoding.UTF8.GetBytes(Approved)))), TestContext.Current.CancellationToken)).ShouldBeSuccess();
}
