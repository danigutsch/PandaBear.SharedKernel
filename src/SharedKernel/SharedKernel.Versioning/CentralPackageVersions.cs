using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SharedKernel.Versioning;

/// <summary>Reads the central package versions of <c>Directory.Packages.props</c> that one consumer project uses.</summary>
internal static partial class CentralPackageVersions
{
    /// <summary>
    /// Returns the version of each package that an applying <c>PackageVersion</c> item includes, after the applying <c>Update</c> items.
    /// </summary>
    /// <remarks>
    /// An item applies when neither it nor its item group has a condition, or each condition is one comparison
    /// <c>'$(Property)' == 'value'</c> or <c>'$(Property)' != 'value'</c> that holds for <paramref name="project" />. As in MSBuild, the
    /// comparison ignores case and a property that the project does not set is empty, so an item that a project selects with
    /// <c>'$(Property)' == 'true'</c> does not apply to a project that leaves the property unset, and its <c>!= 'true'</c> counterpart does.
    /// The property values are the ones that the project file states unconditionally at the top level, such as the
    /// <c>TargetFramework</c> that <see cref="PackageConsumption.AddConsumerProperties" /> adds; the SDK's own properties are not read.
    /// </remarks>
    /// <param name="document">The <c>Directory.Packages.props</c> document.</param>
    /// <param name="project">The consumer project, with the properties that the conditions test.</param>
    /// <returns>The package versions by package ID.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> or <paramref name="project" /> is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">
    /// An item or item group has another condition, or one that tests a property that the project sets conditionally, in a target, or
    /// from another value; an item has no version; two applying items include one package; or an <c>Update</c> names a package that no
    /// item includes.
    /// </exception>
    public static Dictionary<string, string> Read(XDocument document, XDocument project)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(project);

        var properties = ReadProperties(project);
        Dictionary<string, string> versions = new(StringComparer.Ordinal);
        List<XElement> updates = [];
        foreach (var item in document.Descendants("PackageVersion"))
        {
            if (!Applies(item, properties) || !Applies(item.Parent, properties))
            {
                continue;
            }

            var version = (string?)item.Attribute("Version")
                ?? throw new InvalidOperationException("Directory.Packages.props has a PackageVersion without a Version.");
            if ((string?)item.Attribute("Include") is { } include)
            {
                if (!versions.TryAdd(include, version))
                {
                    throw new InvalidOperationException("Directory.Packages.props includes " + include + " more than once for the consumer project.");
                }
            }
            else
            {
                updates.Add(item);
            }
        }

        foreach (var update in updates)
        {
            var id = (string?)update.Attribute("Update")
                ?? throw new InvalidOperationException("Directory.Packages.props has a PackageVersion without Include or Update.");
            if (!versions.ContainsKey(id))
            {
                throw new InvalidOperationException("Directory.Packages.props updates " + id + ", which no PackageVersion includes.");
            }

            versions[id] = (string)update.Attribute("Version")!;
        }

        return versions;
    }

    /// <summary>
    /// Reads the value of each property that <paramref name="project" /> sets, or <see langword="null" /> for a property whose value
    /// the file does not state: one set in a conditional or nested property group, under a condition, from a property, item or
    /// escaped character, or with surrounding white space.
    /// </summary>
    private static Dictionary<string, string?> ReadProperties(XDocument project)
    {
        Dictionary<string, string?> properties = new(StringComparer.OrdinalIgnoreCase);
        foreach (var group in project.Descendants("PropertyGroup"))
        {
            var stated = group.Parent == project.Root && !HasCondition(group);
            foreach (var property in group.Elements())
            {
                var name = property.Name.LocalName;
                if (properties.TryGetValue(name, out var known) && known is null)
                {
                    continue;
                }

                var value = property.Value;
                properties[name] = stated && !HasCondition(property) && value.AsSpan().IndexOfAny('$', '@', '%') < 0 && value.Trim().Length == value.Length
                    ? value
                    : null;
            }
        }

        return properties;
    }

    private static bool HasCondition(XElement element) => (string?)element.Attribute("Condition") is { } condition && condition.Trim().Length != 0;

    private static bool Applies(XElement? element, Dictionary<string, string?> properties)
    {
        if ((string?)element?.Attribute("Condition") is not { } condition || condition.Trim().Length == 0)
        {
            return true;
        }

        var match = PropertyComparison().Match(condition);
        if (!match.Success)
        {
            throw new InvalidOperationException(
                "Directory.Packages.props has a PackageVersion condition that is not one '$(Property)' == 'value' or '$(Property)' != 'value' comparison: "
                + condition.Trim());
        }

        var name = match.Groups["name"].Value;
        var actual = string.Empty;
        if (properties.TryGetValue(name, out var value))
        {
            actual = value ?? throw new InvalidOperationException(
                "Directory.Packages.props has a PackageVersion condition on " + name
                + ", which the consumer project sets conditionally, in a target, or from another value: " + condition.Trim());
        }

        var equal = string.Equals(actual, match.Groups["value"].Value, StringComparison.OrdinalIgnoreCase);
        return match.Groups["operator"].Value == "==" ? equal : !equal;
    }

    [GeneratedRegex(
        @"^\s*'\$\((?<name>[A-Za-z_][A-Za-z0-9_\-]*)\)'\s*(?<operator>==|!=)\s*'(?<value>[^'$@%]*)'\s*$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex PropertyComparison();
}
