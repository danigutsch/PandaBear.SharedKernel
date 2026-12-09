using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the Apple configuration profile of one person says about the calendar and contacts server. It names no credential.</summary>
/// <param name="Group">The group that a person must belong to to receive a profile.</param>
/// <param name="Namespace">The reverse-DNS prefix of every payload identifier; it also seeds the identifiers, so reinstalling replaces the accounts.</param>
/// <param name="HostLabel">The label under the domain at which the server answers.</param>
/// <param name="Organization">The organization name that the profile and its accounts show.</param>
/// <param name="Description">The sentence that names the server; the tool adds that the password is prompted for.</param>
/// <param name="OutputDirectory">The repository-relative directory that profiles are written to.</param>
internal sealed record DavProfileDeclaration(string Group, string Namespace, string HostLabel, string Organization, string Description, string OutputDirectory)
{
    /// <summary>Reads the <c>dav</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, has an unknown field (a password included) or holds an invalid value.</exception>
    internal static DavProfileDeclaration Read(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "dav", ["group", "namespace", "hostLabel", "organization", "description"], ["outputDirectory"]);
        return new(GeneratorValues.Line(fields["group"], "dav.group"), GeneratorValues.Domain(GeneratorValues.Line(fields["namespace"], "dav.namespace")),
            GeneratorValues.Label(fields["hostLabel"], "dav.hostLabel"), GeneratorValues.Line(fields["organization"], "dav.organization"), GeneratorValues.Line(fields["description"], "dav.description"),
            fields.TryGetValue("outputDirectory", out var directory) ? GeneratorValues.Path(directory, "dav.outputDirectory") : "tmp");
    }
}
