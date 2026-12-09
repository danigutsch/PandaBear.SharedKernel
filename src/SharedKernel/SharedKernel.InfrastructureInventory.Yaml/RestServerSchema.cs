using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the per-client verifier bindings and optional host listener of an append-only backup target.</summary>
internal static class RestServerSchema
{
    /// <summary>Reads one native rest-server placement.</summary>
    internal static RestServerService Read(JsonObject service)
    {
        var exposed = service.ContainsKey("httpNetwork") || service.ContainsKey("httpPort");
        string[] fields = ["id", "type", "host", "storageRoot", "accounts"];
        Fields(service, "rest-server service", exposed ? [.. fields, "httpNetwork", "httpPort"] : fields);
        var accounts = Sequence(service, "accounts", item =>
        {
            var account = Fields(item, "rest-server account", "username", "hashParameter", "hashSecret");
            return new RestServerAccount(Text(account["username"], "username"), new ServicePassword(Text(account["hashParameter"], "hashParameter"), Text(account["hashSecret"], "hashSecret")));
        });
        return new RestServerService(Text(service["id"], "id"), Text(service["host"], "host"), Text(service["storageRoot"], "storageRoot"), accounts)
        {
            Http = exposed ? new ServiceHttpEndpoint(Text(service["httpNetwork"], "httpNetwork"), Integer(service, "httpPort")) : null
        };
    }
}
