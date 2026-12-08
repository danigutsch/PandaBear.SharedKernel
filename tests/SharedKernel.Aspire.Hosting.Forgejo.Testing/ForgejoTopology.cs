using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Forgejo.Testing;

/// <summary>Names and composes one pair of Forgejo servers and their durable storage.</summary>
internal sealed class ForgejoTopology
{
    private readonly string _prefix = $"test-forgejo-{Guid.NewGuid():N}";

    /// <summary>Gets the unique runtime name for source.</summary>
    internal string Source => _prefix + "-source";
    /// <summary>Gets the unique runtime name for restored.</summary>
    internal string Restored => _prefix + "-restored";
    /// <summary>Gets the unique runtime name for pg.</summary>
    internal string Pg => _prefix + "-pg";
    /// <summary>Gets the unique runtime name for backup.</summary>
    internal string Backup => _prefix + "-backup";

    /// <summary>Composes the original and recovery servers on dedicated databases of the supplied PostgreSQL server.</summary>
    internal void Add(IDistributedApplicationBuilder builder, IResourceBuilder<PostgresServerResource> server)
    {
        server.WithContainerName(Pg)
            .WithImageTag("18.6-trixie").WithImageSHA256("e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42");
        var liveDb = server.AddDatabase("source-db", "forgejo_source_db");
        var recoveryDb = server.AddDatabase("restored-db", "forgejo_restored_db");
        builder.AddForgejo("original", liveDb).WithContainerName(Source).WithDataVolumes(Source + "-data", Source + "-config")
            .WithEnvironment("FORGEJO__server__ROOT_URL", "https://forgejo.example.test/");
        builder.AddForgejo("recovered", recoveryDb).WithContainerName(Restored).WithDataVolumes(Restored + "-data", Restored + "-config")
            .WithEnvironment("FORGEJO__server__ROOT_URL", "https://forgejo.example.test/").WithExplicitStart();
    }

}
