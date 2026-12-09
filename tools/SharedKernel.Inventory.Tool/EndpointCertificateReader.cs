using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.EndpointDeclaration;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the <c>certificates</c> section of an endpoint declaration.</summary>
internal static class EndpointCertificateReader
{
    private const int DefaultMinimumDays = 21;

    /// <summary>Reads and validates the section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid value.</exception>
    internal static EndpointCertificateSection Read(YamlValue node)
    {
        var fields = Fields(node, ["endpoints"], ["minDays", "warnDays", "trust"]);
        var minimum = fields.TryGetValue("minDays", out var min) ? Count(min, 3650) : DefaultMinimumDays;
        int? warning = fields.TryGetValue("warnDays", out var warn) ? Count(warn, 3650) : null;
        var targets = Items(fields["endpoints"]).Select(Target).ToArray();
        if (targets.Length == 0 || warning < minimum || targets.Select(static t => $"{t.Host}|{t.Port}|{t.Name}").Distinct(StringComparer.OrdinalIgnoreCase).Count() != targets.Length)
        {
            throw new FormatException("certificates must list each endpoint once, and warnDays must not be below minDays.");
        }

        return new(minimum, warning, Optional(fields, "trust", FileReference), targets);
    }

    private static EndpointCertificateTarget Target(YamlValue node)
    {
        var fields = Fields(node, ["host", "port"], ["name", "renewerLog"]);
        var host = Host(fields["host"]);
        var name = fields.TryGetValue("name", out var value) ? Host(value) : host;
        return new(host, Port(fields["port"]), name, Optional(fields, "renewerLog", RenewerLog));
    }

    private static EndpointRenewerLog RenewerLog(YamlValue node)
    {
        var fields = Fields(node, ["file"], ["decisions", "errors"]);
        var decisions = List(fields, "decisions", static value => Text(value));
        var errors = List(fields, "errors", static value => Text(value));
        return new(FileReference(fields["file"]), decisions.Count > 0 ? decisions : EndpointRenewerLog.DefaultDecisions, errors.Count > 0 ? errors : EndpointRenewerLog.DefaultErrors);
    }
}
