using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the declared Gatus and ntfy service origins and the error-header policy.</summary>
internal static class MonitoringSchema
{
    /// <summary>Parses one strict monitoring pair declaration.</summary>
    internal static MonitoringPair Read(JsonNode? node)
    {
        var map = Fields(node, "monitoring pair", "id", "statusIngress", "authorizationEndpoint", "directStatus", "notifications",
            "standbyStatus", "standbyNotifications", "topic", "requiredErrorHeaders", "forbiddenErrorHeaders");
        Uri Address(string name) => Uri.TryCreate(Text(map[name], name), UriKind.Absolute, out var address)
            ? address : throw new FormatException("Expected an absolute monitoring address for " + name + ".");
        return new MonitoringPair
        {
            Id = Text(map["id"], "id"),
            StatusIngress = Address("statusIngress"),
            AuthorizationEndpoint = Address("authorizationEndpoint"),
            DirectStatus = Address("directStatus"),
            Notifications = Address("notifications"),
            StandbyStatus = Address("standbyStatus"),
            StandbyNotifications = Address("standbyNotifications"),
            Topic = Text(map["topic"], "topic"),
            RequiredErrorHeaders = Sequence(map, "requiredErrorHeaders", static header => Text(header, "header")),
            ForbiddenErrorHeaders = Sequence(map, "forbiddenErrorHeaders", static header => Text(header, "header"))
        };
    }
}
