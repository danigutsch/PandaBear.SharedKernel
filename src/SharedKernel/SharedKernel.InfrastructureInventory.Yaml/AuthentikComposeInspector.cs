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
            if (database is null || !Approve(application.Database, AuthentikDataServices.Database(database, application.StandbySystemIdentifier), native, images)
                || !Approve(application.Id, AuthentikWriterContract.Render(application, database, host, "server"), native, images)
                || !Approve(application.Id + "-worker", AuthentikWriterContract.Render(application, database, host, "worker"), native, images))
            {
                return false;
            }

            if (application.StandbySystemIdentifier is not null && !Approve(application.Id + "-cache", AuthentikDataServices.Cache(application), native, images))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Approve(string name, JsonObject expected, JsonObject services, Dictionary<string, string> images)
    {
        if (services[name] is not JsonObject actual || actual.Count != expected.Count || !expected.All(field => field.Key == "volumes"
            ? SameMounts(actual[field.Key], field.Value!.AsArray()) : JsonNode.DeepEquals(actual[field.Key], field.Value)))
        {
            return false;
        }

        return images.TryAdd(name, (string)expected["image"]!);
    }

    private static bool SameMounts(JsonNode? mounts, JsonArray expected) => mounts is JsonArray actual && actual.Count == expected.Count
        && expected.All(required => actual.Any(candidate => JsonNode.DeepEquals(candidate, required)));
}
