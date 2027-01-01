using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Models Technitium users, per-user permissions and long-lived tokens, including the rights each token carries.</summary>
internal sealed class FakeTechnitiumTokens : FakeTechnitium
{
    private readonly Dictionary<string, string> passwords = new(StringComparer.OrdinalIgnoreCase);
    private int issued;

    /// <summary>Gets the tokens that are currently valid, mapped to their user.</summary>
    public Dictionary<string, string> Tokens { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the users that exist.</summary>
    public HashSet<string> Users { get; } = new(["admin"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the permission strings that were set, keyed by section.</summary>
    public Dictionary<string, string> Permissions { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets whether a token may read the metrics endpoint.</summary>
    public bool MayReadMetrics { get; set; } = true;

    /// <summary>Gets or sets whether a token may read Settings and Administration.</summary>
    public bool MayReadAdministration { get; set; }

    /// <summary>Gets or sets the text of a privileged-probe answer that replaces the native one; null keeps native behavior.</summary>
    public string? PrivilegedBody { get; set; }

    /// <summary>Gets or sets the metrics body.</summary>
    public string MetricsBody { get; set; } = "# HELP uptime_seconds Uptime\nuptime_seconds 12\n";

    /// <summary>Registers a token owned by a user, as if minted earlier.</summary>
    public string Issue(string user)
    {
        var token = $"fixture-metrics-token-{++issued:D3}-abcdefghijklmnopqrstuvwxyz0123456789";
        Tokens[token] = user;
        return token;
    }

    /// <summary>Gets the password supplied when the user was created, or null.</summary>
    public string? PasswordOf(string user) => passwords.GetValueOrDefault(user);

    /// <inheritdoc />
    protected override string? Route(TechnitiumRequest request)
    {
        if (request.Path == "user/createToken")
        {
            return CreateToken(request);
        }

        if (request.Bearer is { } bearer && Tokens.ContainsKey(bearer))
        {
            return Read(request.Path);
        }

        return request.Bearer == Session ? Administer(request) : """{"status":"invalid-token"}""";
    }

    private string CreateToken(TechnitiumRequest request)
    {
        var form = request.Form;
        return passwords.TryGetValue(form["user"], out var secret) && secret == form["pass"] && request.Bearer is null
            ? $$"""{"status":"ok","username":"{{form["user"]}}","tokenName":"{{form["tokenName"]}}","token":"{{Issue(form["user"])}}"}"""
            : """{"status":"error","errorMessage":"Invalid username or password."}""";
    }

    private string Read(string path) => path switch
    {
        "dashboard/metrics/text" => MayReadMetrics ? MetricsBody : Denied,
        "settings/get" or "admin/users/list" => PrivilegedBody ?? (MayReadAdministration ? Ok() : Denied),
        _ => Denied
    };

    private string? Administer(TechnitiumRequest request)
    {
        var form = request.Form;
        switch (request.Path)
        {
            case "admin/users/list":
                return Ok(new JsonObject { ["users"] = new JsonArray(Users.Select(user => (JsonNode?)new JsonObject { ["username"] = user }).ToArray()) }.ToJsonString());
            case "admin/users/create":
                Users.Add(form["user"]);
                passwords[form["user"]] = form["pass"];
                return Ok();
            case "admin/permissions/set":
                Permissions[form["section"]] = form["userPermissions"];
                return Ok();
            case "admin/sessions/delete":
                foreach (var token in Tokens.Keys.Where(token => token.StartsWith(form["partialToken"], StringComparison.Ordinal)).ToArray())
                {
                    Tokens.Remove(token);
                }

                return Ok();
            case "admin/users/delete":
                Users.Remove(form["user"]);
                foreach (var token in Tokens.Where(pair => pair.Value == form["user"]).Select(pair => pair.Key).ToArray())
                {
                    Tokens.Remove(token);
                }

                return Ok();
            default:
                return null;
        }
    }
}
