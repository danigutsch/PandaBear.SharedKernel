using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Approves every physical resource emitted for an Authentik declaration and its dedicated database.</summary>
internal static class AuthentikComposeInspector
{
    /// <summary>Adds verified images for the database, both writers and any dormant cache.</summary>
    internal static bool Add(AuthentikService[] applications, InventoryService[] declared, InventoryHost host, JsonObject native, Dictionary<string, string> images)
    {
        foreach (var application in applications)
        {
            var database = declared.OfType<PostgresService>().SingleOrDefault(item => item.Id == application.Database && item.Host == application.Host);
            if (database is null || !ComposeResourceContract.Add(application.Database, AuthentikDataServices.Database(database, application.StandbySystemIdentifier), native, images)
                || !ComposeResourceContract.Add(application.Id, AuthentikWriterContract.Render(application, database, host, "server"), native, images)
                || !ComposeResourceContract.Add(application.Id + "-worker", AuthentikWriterContract.Render(application, database, host, "worker"), native, images))
            {
                return false;
            }

            if (application.StandbySystemIdentifier is not null && !ComposeResourceContract.Add(application.Id + "-cache", AuthentikDataServices.Cache(application), native, images))
            {
                return false;
            }
        }

        return true;
    }
}
