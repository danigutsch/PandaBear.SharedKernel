using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and updates only the selected Technitium zone through its v15 bearer-authenticated form API.</summary>
internal sealed class TechnitiumApi(HttpClient http)
{
    /// <summary>Obtains a bearer session using credentials in a form body.</summary>
    /// <exception cref="InvalidDataException">The response lacks a usable bearer session.</exception>
    internal async Task Login(string user, string password, CancellationToken ct)
    {
        var response = await Post("user/login", new() { ["user"] = user, ["pass"] = password }, ct).ConfigureAwait(false);
        var token = (string?)response["token"];
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidDataException("DNS administration login did not return a session.");
        }

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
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
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/" + path) { Content = new FormUrlEncodedContent(fields) };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        var body = response.IsSuccessStatusCode ? await BoundedReader.ReadContent(response.Content, 4_194_304, deadline.Token).ConfigureAwait(false) : null;
        if (body is null || JsonNode.Parse(body) is not JsonObject json || (string?)json["status"] != "ok")
        {
            throw new InvalidDataException("The DNS administration API refused the request or returned an invalid response.");
        }

        return json;
    }

    private static IEnumerable<JsonObject> Items(JsonObject response, string key)
        => (response["response"]?[key]?.AsArray() ?? throw Invalid()).Select(x => x?.AsObject() ?? throw Invalid());

    private static string Text(JsonObject node, string key) => (string?)node[key] ?? throw Invalid();

    private static string Name(JsonObject node, string key) => PrimaryDnsZone.CanonicalName(Text(node, key));

    private static InvalidDataException Invalid() => new("Incomplete DNS administration response.");
}
