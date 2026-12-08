using System.Buffers;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Renders an Ansible inventory from provider-neutral inventory data.</summary>
public static class AnsibleInventoryRenderer
{
    /// <summary>Renders a static inventory compatible with Ansible's YAML inventory plugin.</summary>
    /// <param name="inventory">The inventory to render.</param>
    /// <param name="connectionNetwork">The network supplying one connection address per host, or null to use aliases.</param>
    /// <returns>The rendered document or validation errors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> is <see langword="null"/>.</exception>
    public static Result<string> Render(Inventory inventory, string? connectionNetwork = null)
    {
        if (InventoryValidator.Validate(inventory).TryGetError(out var inventoryError))
        {
            return Result<string>.FromError(inventoryError);
        }

        var validation = ValidateProjection(inventory, connectionNetwork);
        if (validation.TryGetError(out var error))
        {
            return Result<string>.FromError(error);
        }

        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" });
        writer.WriteStartObject();
        writer.WriteStartObject("all");
        var hosts = inventory.Hosts.OrderBy(static host => host.Id, StringComparer.Ordinal).ToArray();
        var variables = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (variable, network) in inventory.AnsibleAddressVariables)
        {
            variables.Add(variable, network);
        }

        if (connectionNetwork is not null)
        {
            variables["ansible_host"] = connectionNetwork;
        }

        WriteHosts(writer, hosts, variables);
        WriteGroups(writer, inventory.Roles, hosts);
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.Flush();
        return Result.Ok(Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n");
    }

    private static void WriteHosts(Utf8JsonWriter writer, InventoryHost[] hosts, SortedDictionary<string, string> variables)
    {
        writer.WriteStartObject("hosts");
        foreach (var host in hosts)
        {
            writer.WriteStartObject(host.Id);
            foreach (var (variable, network) in variables)
            {
                var address = host.Addresses.Single(address => StringComparer.Ordinal.Equals(address.NetworkId, network));
                writer.WriteString(variable, IPAddress.Parse(address.Value).ToString());
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteGroups(Utf8JsonWriter writer, IReadOnlyList<InventoryRole> roles, InventoryHost[] hosts)
    {
        var memberships = hosts.SelectMany(static host => host.RoleIds.Distinct(StringComparer.Ordinal)
            .Select(role => (Role: role, Host: host.Id))).ToLookup(static pair => pair.Role, static pair => pair.Host, StringComparer.Ordinal);
        writer.WriteStartObject("children");
        foreach (var role in roles.OrderBy(static role => role.Id, StringComparer.Ordinal))
        {
            writer.WriteStartObject(role.Id);
            writer.WriteStartObject("hosts");
            foreach (var host in memberships[role.Id])
            {
                writer.WriteStartObject(host);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static Result ValidateProjection(Inventory inventory, string? connectionNetwork)
    {
        var errors = new ValidationErrors();
        for (var index = 0; index < inventory.Hosts.Count; index++)
        {
            var id = inventory.Hosts[index].Id;
            if (!id.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.'))
            {
                Report(errors, string.Create(CultureInfo.InvariantCulture, $"hosts[{index}].id"), "Use an Ansible host alias containing only ASCII letters, digits, hyphens, underscores, and periods.");
            }
        }

        for (var index = 0; index < inventory.Roles.Count; index++)
        {
            var id = inventory.Roles[index].Id;
            if (id is "all" or "ungrouped" || char.IsAsciiDigit(id[0])
                || !id.All(static ch => char.IsAsciiLetterOrDigit(ch) || ch == '_'))
            {
                Report(errors, string.Create(CultureInfo.InvariantCulture, $"roles[{index}].id"), "Use a non-reserved Ansible group name.");
            }
        }

        if (connectionNetwork is not null)
        {
            if (inventory.AnsibleAddressVariables.TryGetValue("ansible_host", out var declaredNetwork)
                && !StringComparer.Ordinal.Equals(declaredNetwork, connectionNetwork))
            {
                Report(errors, "connectionNetwork", "The connection network conflicts with the declared ansible_host projection.");
            }
            else
            {
                AnsibleAddressProjection.ValidateNetwork(inventory, connectionNetwork, "connectionNetwork", errors);
            }
        }

        return errors.HasErrors ? errors.ToResult() : Result.Ok();
    }

    private static void Report(ValidationErrors errors, string field, string message) =>
        errors.Add(Result.Invalid(detail: message, field: field, message: message));
}
