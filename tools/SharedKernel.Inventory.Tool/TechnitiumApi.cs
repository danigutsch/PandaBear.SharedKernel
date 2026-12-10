using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and updates only the selected Technitium zone through its v15 bearer-authenticated form API.</summary>
internal sealed class TechnitiumApi(HttpClient http)
{
    private string account = string.Empty;

    /// <summary>Signs in as an account that must hold no Administration permission, and refuses one that does before any other request.</summary>
    /// <exception cref="InvalidDataException">The response lacks a usable bearer session.</exception>
    /// <exception cref="TechnitiumPrivilegeRefusal">The account holds an Administration right, or the server did not report its rights.</exception>
    internal async Task Login(string user, string password, CancellationToken ct)
    {
        var response = await Post("user/login", new() { ["user"] = user, ["pass"] = password, ["includeInfo"] = "true" }, ct).ConfigureAwait(false);
        Open(response);
        account = user;
        var granted = Administration(response);
        if (granted is null || granted.Count > 0)
        {
            await Logout(CancellationToken.None).ConfigureAwait(false);
            throw new TechnitiumPrivilegeRefusal(granted is null
                ? $"Refused before any change: the DNS server did not report the permissions of account '{user}', so it cannot be shown to hold no Administration permission."
                : TechnitiumPrivilegeRefusal.Text(user, granted));
        }
    }

    /// <summary>Signs in as an account that the command needs to be an administrator, without inspecting its permissions.</summary>
    /// <exception cref="InvalidDataException">The response lacks a usable bearer session.</exception>
    internal async Task LoginAsAdministrator(string user, string password, CancellationToken ct)
    {
        Open(await Post("user/login", new() { ["user"] = user, ["pass"] = password }, ct).ConfigureAwait(false));
    }

    private void Open(JsonObject response)
    {
        var token = (string?)response["token"];
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidDataException("DNS administration login did not return a session.");
        }

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>Lists the Administration rights a login response grants, or null when the response does not report the account's permissions.</summary>
    private static List<string>? Administration(JsonObject response)
    {
        if (response["info"]?["permissions"]?["Administration"] is not JsonObject section)
        {
            return null;
        }

        var granted = new List<string>();
        foreach (var (field, name) in new[] { ("canView", "View"), ("canModify", "Modify"), ("canDelete", "Delete") })
        {
            if (section[field] is not JsonValue value || !value.TryGetValue<bool>(out var allowed))
            {
                return null;
            }

            if (allowed)
            {
                granted.Add(name);
            }
        }

        return granted;
    }

    /// <summary>Closes the short-lived administration session.</summary>
    internal async Task Logout(CancellationToken ct)
    {
        await Post("user/logout", [], ct).ConfigureAwait(false);
        http.DefaultRequestHeaders.Authorization = null;
    }

    /// <summary>Reads native zone names and their ownership types.</summary>
    internal async Task<IReadOnlyDictionary<string, string>> Zones(CancellationToken ct)
    {
        var response = await Post("zones/list", [], ct).ConfigureAwait(false);
        return Items(response, "zones").ToDictionary(item => Name(item, "name"), item => Text(item, "type"), StringComparer.Ordinal);
    }

    /// <summary>
    /// Confirms that a zone the listing did not show does not exist, because a listing omits a zone the account may not view.
    /// A read of an absent zone is answered with "No such zone was found", or, when an enclosing zone exists, with that zone's records under its own name.
    /// </summary>
    /// <param name="zone">The declared zone name.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="TechnitiumPrivilegeRefusal">The account may not view the zone or the zone that encloses it.</exception>
    /// <exception cref="InvalidDataException">The server gave any other answer.</exception>
    internal async Task ConfirmAbsent(string zone, CancellationToken ct)
    {
        var response = await Exchange("zones/records/get", new() { ["domain"] = zone, ["zone"] = zone, ["listZone"] = "true" }, ct).ConfigureAwait(false);
        var status = (string?)response?["status"];
        if (status == "ok" && (string?)response!["response"]?["zone"]?["name"] is { Length: > 0 } enclosing
            && !PrimaryDnsZone.CanonicalName(enclosing).Equals(zone, StringComparison.Ordinal))
        {
            return;
        }

        var error = status == "error" ? (string?)response!["errorMessage"] : null;
        if (error is not null && error.StartsWith("No such zone was found", StringComparison.Ordinal))
        {
            return;
        }

        if (error == "Access was denied.")
        {
            throw new TechnitiumPrivilegeRefusal(TechnitiumPrivilegeRefusal.HiddenZone(account, zone));
        }

        throw new InvalidDataException("The DNS administration API refused the request or returned an invalid response.");
    }

    /// <summary>Reads supported records and metadata from a declared zone.</summary>
    /// <exception cref="InvalidDataException">A native record or required field is missing.</exception>
    internal async Task<IReadOnlyList<AuthoritativeDnsRecord>> Records(string zone, CancellationToken ct)
    {
        var response = await Post("zones/records/get", new() { ["domain"] = zone, ["zone"] = zone, ["listZone"] = "true" }, ct).ConfigureAwait(false);
        var records = new List<AuthoritativeDnsRecord>();
        foreach (var item in Items(response, "records"))
        {
            var type = Text(item, "type");
            if (type is not ("A" or "SRV" or "TXT"))
            {
                continue;
            }

            var data = item["rData"]?.AsObject() ?? throw Invalid();
            DnsRecordData parsed = type switch
            {
                "A" => new DnsAddressData(Text(data, "ipAddress")),
                "TXT" => new DnsTextData((string?)data["text"] ?? string.Concat((data["characterStrings"]?.AsArray() ?? throw Invalid())
                    .Select(x => (string?)x ?? throw Invalid()))),
                _ => new DnsServiceData((ushort)(data["priority"] ?? throw Invalid()), (ushort)(data["weight"] ?? throw Invalid()),
                    (ushort)(data["port"] ?? throw Invalid()), Text(data, "target") == "." ? "." : Name(data, "target"))
            };
            var comment = ((string?)item["comments"])?.Trim();
            records.Add(new(Name(item, "name"), parsed, (int)(item["ttl"] ?? throw Invalid()), (bool?)item["disabled"] ?? false,
                string.IsNullOrEmpty(comment) ? null : comment));
        }

        return records;
    }

    /// <summary>Creates a missing primary zone.</summary>
    internal async Task Create(string zone, CancellationToken ct)
        => _ = await Post("zones/create", new() { ["zone"] = zone, ["type"] = "Primary" }, ct).ConfigureAwait(false);

    /// <summary>Adds a record or updates the exact current data supplied by the plan.</summary>
    internal async Task Write(string zone, AuthoritativeDnsRecord desired, AuthoritativeDnsRecord? current, CancellationToken ct)
    {
        var form = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["zone"] = zone,
            ["domain"] = desired.Name,
            ["type"] = desired.Data.Type,
            ["ttl"] = desired.Ttl.ToString(CultureInfo.InvariantCulture),
            ["comments"] = desired.Comments ?? "",
            ["disable"] = desired.Disabled ? "true" : "false"
        };
        if (current is null)
        {
            form["overwrite"] = "false";
        }
        else
        {
            Data(form, current.Data, false);
        }

        Data(form, desired.Data, current is not null);
        await Post(current is null ? "zones/records/add" : "zones/records/update", form, ct).ConfigureAwait(false);
    }

    private static void Data(Dictionary<string, string> form, DnsRecordData data, bool replacement)
    {
        switch (data)
        {
            case DnsAddressData address:
                form[replacement ? "newIpAddress" : "ipAddress"] = address.Address;
                break;
            case DnsTextData text:
                form[replacement ? "newText" : "text"] = text.Text;
                break;
            case DnsServiceData service:
                form[replacement ? "newPriority" : "priority"] = service.Priority.ToString(CultureInfo.InvariantCulture);
                form[replacement ? "newWeight" : "weight"] = service.Weight.ToString(CultureInfo.InvariantCulture);
                form[replacement ? "newPort" : "port"] = service.Port.ToString(CultureInfo.InvariantCulture);
                form[replacement ? "newTarget" : "target"] = service.Target;
                break;
        }
    }

    /// <summary>Posts a bounded authenticated form request without including native responses in diagnostics.</summary>
    /// <exception cref="InvalidDataException">The native administration response is incomplete or invalid.</exception>
    internal async Task<JsonObject> Post(string path, Dictionary<string, string> fields, CancellationToken ct)
    {
        var json = await Exchange(path, fields, ct).ConfigureAwait(false);
        if (json is null || (string?)json["status"] != "ok")
        {
            throw new InvalidDataException("The DNS administration API refused the request or returned an invalid response.");
        }

        return json;
    }

    /// <summary>Posts a bounded authenticated form request and returns the parsed answer whatever its status, or null when it is not a JSON object.</summary>
    private async Task<JsonObject?> Exchange(string path, Dictionary<string, string> fields, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/" + path) { Content = new FormUrlEncodedContent(fields) };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        var body = response.IsSuccessStatusCode ? await BoundedReader.ReadContent(response.Content, 4_194_304, deadline.Token).ConfigureAwait(false) : null;
        return body is not null && JsonNode.Parse(body) is JsonObject json ? json : null;
    }

    private static IEnumerable<JsonObject> Items(JsonObject response, string key)
        => (response["response"]?[key]?.AsArray() ?? throw Invalid()).Select(x => x?.AsObject() ?? throw Invalid());

    private static string Text(JsonObject node, string key) => (string?)node[key] ?? throw Invalid();

    private static string Name(JsonObject node, string key) => PrimaryDnsZone.CanonicalName(Text(node, key));

    private static InvalidDataException Invalid() => new("Incomplete DNS administration response.");
}
