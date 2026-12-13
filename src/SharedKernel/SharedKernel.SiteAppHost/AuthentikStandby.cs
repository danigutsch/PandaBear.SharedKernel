using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.SiteAppHost;

/// <summary>Preserves the standby Compose profile whose application processes remain off while the database stays available.</summary>
internal static class AuthentikStandby
{
    /// <summary>Requires the expected existing replica before the image's initialization entrypoint executes.</summary>
    internal static void GuardDatabase(IResourceBuilder<PostgresServerResource> database, string system)
    {
        database.PublishAsDockerComposeService((_, node) =>
        {
            node.StopGracePeriod = "120s";
            node.Entrypoint.Clear();
            node.Entrypoint.Add("/bin/sh");
            node.Command.Clear();
            foreach (var argument in AuthentikComposeProfile.StandbyArguments(system))
            {
                node.Command.Add(argument);
            }
        });
    }

    /// <summary>Keeps the server and the worker off until an operator selects the application profile.</summary>
    internal static void GateWriters(IResourceBuilder<ContainerResource>[] writers)
    {
        foreach (var writer in writers)
        {
            writer.PublishAsDockerComposeService((_, node) => node.Profiles.Add("app"));
        }
    }
}
