using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The configuration, HTTP store, restart and backup halves of the in-memory appliance.</summary>
internal sealed partial class FakeHomeAssistantCore
{
    private readonly Lock gate = new();
    private int down;

    /// <summary>Gets or sets a value indicating whether the appliance's own configuration check accepts the files on disk.</summary>
    public bool ConfigurationValid { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the restart service is acknowledged but the appliance keeps running.</summary>
    public bool RestartIgnored { get; set; }

    /// <summary>Gets or sets a value indicating whether the answer to the restart service is lost on its way back.</summary>
    public bool ReplyLost { get; set; }

    /// <summary>Gets or sets a value indicating whether the store answers with a staged trial that is not an object.</summary>
    public bool MalformedPending { get; set; }

    /// <summary>Gets or sets how many probes find the appliance down after a restart.</summary>
    public int DownProbes { get; set; } = 3;

    /// <summary>Gets or sets a value indicating whether the gateway in front of the appliance answers 502.</summary>
    public bool GatewayDown { get; set; }

    /// <summary>Gets or sets a value indicating whether the upload route refuses every archive.</summary>
    public bool UploadRefused { get; set; }

    /// <summary>Gets or sets a value indicating whether the delete command is acknowledged and removes nothing.</summary>
    public bool DeleteIgnored { get; set; }

    /// <summary>Gets or sets a value indicating whether the relayed Supervisor delete is acknowledged and removes nothing.</summary>
    public bool SupervisorIgnored { get; set; }

    /// <summary>Gets or sets a value indicating whether the relayed Supervisor delete wrongly removes the backup from every location.</summary>
    public bool SupervisorDeletesEverywhere { get; set; }

    /// <summary>Gets the requests that the relayed Supervisor command received.</summary>
    public List<JsonObject> SupervisorRequests { get; } = [];

    /// <summary>Gets or sets a value indicating whether the promote command is acknowledged and changes nothing.</summary>
    public bool PromoteIgnored { get; set; }

    /// <summary>Gets or sets a value indicating whether the HTTP store answers without a stable configuration.</summary>
    public bool MalformedStore { get; set; }

    /// <summary>Gets or sets a value indicating whether the upload never reaches the appliance, as when the connection is lost.</summary>
    public bool UploadLost { get; set; }

    /// <summary>Gets or sets the raw body that the configuration check answers instead of its verdict, or null.</summary>
    public string? CheckBody { get; set; }

    /// <summary>Gets a value indicating whether the answers below replace the real ones.</summary>
    public bool Replaced { get; private set; }

    /// <summary>Gets or sets what the HTTP store answers to a read when <see cref="Replaced"/> is set.</summary>
    public JsonNode? StoreReply { get; set; }

    /// <summary>Gets or sets what the backup listing answers when <see cref="Replaced"/> is set.</summary>
    public JsonNode? InfoReply { get; set; }

    /// <summary>Gets or sets what the configure command answers after it staged the trial when <see cref="Replaced"/> is set.</summary>
    public JsonNode? ConfigureReply { get; set; }

    /// <summary>Makes the appliance answer the stored replies instead of the real ones.</summary>
    public void Replace(JsonNode? store = null, JsonNode? info = null, JsonNode? configure = null)
    {
        (StoreReply, InfoReply, ConfigureReply, Replaced) = (store, info, configure, true);
    }

    /// <summary>Gets or sets the confirmed HTTP configuration.</summary>
    public JsonObject Stable { get; set; } = new() { ["server_port"] = 8123, ["ssl_profile"] = "modern", ["created_at"] = "2026-08-30T00:00:00+00:00", ["error"] = null, ["error_message"] = null };

    /// <summary>Gets or sets the staged trial.</summary>
    public JsonObject? Pending { get; set; }

    /// <summary>Gets or sets the configuration that the running process serves.</summary>
    public JsonObject Active { get; set; } = new() { ["server_port"] = 8123 };

    /// <summary>Gets the number of restart service calls.</summary>
    public int RestartCalls { get; private set; }

    /// <summary>Gets the HTTP configurations that were staged.</summary>
    public List<JsonObject> Staged { get; } = [];

    /// <summary>Gets the backups by identifier with the agents that hold them.</summary>
    public Dictionary<string, List<string>> Backups { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the agent of each upload.</summary>
    public List<string> Uploads { get; } = [];

    /// <summary>Makes the next probes of the root and of the published path fail as if the process were down. A request of any other kind means the process is back.</summary>
    public void Restarting(int probes)
    {
        lock (gate)
        {
            down = probes;
        }
    }

    /// <summary>Tells whether the request must be dropped because the process is down.</summary>
    public bool Drop(string path)
    {
        lock (gate)
        {
            if (path is not ("/" or "/ingress/"))
            {
                down = 0;
                return false;
            }

            if (down <= 0)
            {
                return false;
            }

            down--;
            return true;
        }
    }

    /// <summary>Answers the routes that need no login, or returns null.</summary>
    public (int Status, string Json)? Open(string path) => path switch
    {
        "/" => (200, "{}"),
        "/ingress/" => GatewayDown ? (502, "{}") : (Active["use_x_forwarded_for"]?.GetValue<bool>() == true ? 200 : 400, "{}"),
        _ => null
    };

    /// <summary>Answers an authenticated route, or returns null.</summary>
    public (int Status, string Json)? Route(string method, string path, string query, string body)
    {
        switch (method, path)
        {
            case ("POST", "/api/config/core/check_config"):
                return CheckBody is not null ? (200, CheckBody) : (200, new JsonObject { ["result"] = ConfigurationValid ? "valid" : "invalid", ["errors"] = ConfigurationValid ? null : "private upstream text", ["warnings"] = null }.ToJsonString());
            case ("POST", "/api/services/homeassistant/restart"):
                RestartCalls++;
                if (!ConfigurationValid)
                {
                    return (400, "{}");
                }

                if (!RestartIgnored)
                {
                    Restarting(DownProbes);
                    Active = (Pending ?? Stable).DeepClone().AsObject();
                }

                return (200, "[]");
            case ("POST", "/api/backup/upload"):
                var agent = AgentId().Match(query).Groups[1].Value;
                Uploads.Add(agent);
                var slug = Slug().Match(body);
                if (UploadRefused || !slug.Success)
                {
                    return (400, "{}");
                }

                Hold(slug.Groups[1].Value, agent);
                return (201, """{"backup_id":"stored"}""");
            default:
                return null;
        }
    }

    /// <summary>Answers a WebSocket command, or returns null when it is not one of this half's.</summary>
    public JsonNode? Command(string type, JsonObject request)
    {
        switch (type)
        {
            case "http/config" when Replaced && StoreReply is not null:
                return StoreReply.DeepClone();
            case "http/config" when MalformedStore:
                return new JsonObject { ["stable"] = 5 };
            case "http/config" when MalformedPending:
                return new JsonObject { ["stable"] = Stable.DeepClone(), ["pending"] = 5 };
            case "http/config":
                return new JsonObject { ["stable"] = Stable.DeepClone(), ["pending"] = Pending?.DeepClone(), ["revert_at"] = null };
            case "http/config/configure":
                var config = request["config"]!.AsObject();
                Staged.Add(config.DeepClone().AsObject());
                if (JsonNode.DeepEquals(Without(config), Without(Pending ?? Stable)))
                {
                    return Replaced ? ConfigureReply?.DeepClone() : new JsonObject { ["restart"] = false };
                }

                config["created_at"] = "2026-08-30T00:05:00+00:00";
                Pending = config.DeepClone().AsObject();
                Active = config.DeepClone().AsObject();
                Restarting(3);
                return Replaced ? ConfigureReply?.DeepClone() : new JsonObject { ["restart"] = true };
            case "http/config/promote" when Pending is not null:
                if (!PromoteIgnored)
                {
                    Stable = Pending;
                    Pending = null;
                }

                return new JsonObject();
            case "backup/info" when Replaced && InfoReply is not null:
                return InfoReply.DeepClone();
            case "backup/info":
                return new JsonObject
                {
                    ["backups"] = new JsonArray([.. Backups.Select(static pair => (JsonNode)new JsonObject
                    {
                        ["backup_id"] = pair.Key,
                        ["agents"] = new JsonObject(pair.Value.Select(static agent => KeyValuePair.Create(agent, (JsonNode?)new JsonObject { ["protected"] = false })))
                    })])
                };
            case "backup/delete":
                if (!DeleteIgnored)
                {
                    Backups.Remove((string)request["backup_id"]!);
                }

                return new JsonObject { ["agent_errors"] = new JsonObject() };
            case "supervisor/api":
                SupervisorRequests.Add(request.DeepClone().AsObject());
                var location = request["data"]?["location"];
                var scoped = (string?)request["endpoint"] is { } endpoint && endpoint.StartsWith("/backups/", StringComparison.Ordinal) && (string?)request["method"] == "delete" && location is null;
                if (scoped && !SupervisorIgnored)
                {
                    var slug = ((string)request["endpoint"]!)["/backups/".Length..];
                    if (SupervisorDeletesEverywhere)
                    {
                        Backups.Remove(slug);
                    }
                    else if (Backups.TryGetValue(slug, out var held))
                    {
                        held.Remove("hassio.local");
                    }
                }

                return new JsonObject();
            default:
                return null;
        }
    }

    /// <summary>Records that an agent holds the backup.</summary>
    public void Hold(string id, string agent)
    {
        if (!Backups.TryGetValue(id, out var agents))
        {
            Backups[id] = agents = [];
        }

        if (!agents.Contains(agent))
        {
            agents.Add(agent);
        }
    }

    private static JsonObject Without(JsonObject config)
    {
        var copy = config.DeepClone().AsObject();
        foreach (var meta in new[] { "created_at", "error", "error_message" })
        {
            copy.Remove(meta);
        }

        return copy;
    }

    [GeneratedRegex(@"agent_id=([^&]*)", RegexOptions.CultureInvariant)]
    private static partial Regex AgentId();

    [GeneratedRegex(@"""slug""\s*:\s*""([^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex Slug();
}
