using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads a declaration and replaces each list that is written as <c>each: { from, where, with, as }</c> by the list it produces from the site store's
/// rosters. Text that has no such list is read unchanged, and everything outside the replaced lists keeps its bytes.
/// </summary>
internal static class SiteYaml
{
    private const int MaxExpanded = 1_048_576;

    /// <summary>Parses the declaration and expands its templates.</summary>
    /// <exception cref="FormatException">The YAML or a template is invalid.</exception>
    /// <exception cref="CustodyRefusalException">A roster that a template names cannot be read.</exception>
    internal static YamlValue Read(string text)
    {
        var document = YamlDocument.Read(text);
        var templates = new List<YamlValue>();
        Collect(document, templates);
        if (templates.Count == 0)
        {
            return document;
        }

        var expanded = new StringBuilder(text);
        foreach (var template in templates.OrderByDescending(static node => node.Start))
        {
            var list = new StringBuilder();
            TemplateData.Write(list, TemplateEach.Is(template) ? TemplateEach.Evaluate(template.Entries[0].Value, null) : TemplateEach.Include(template));
            expanded.Remove(template.Start, template.End - template.Start).Insert(template.Start, list.ToString());
        }

        return expanded.Length > MaxExpanded ? throw new FormatException("The expanded declaration is too large.") : YamlDocument.Read(expanded.ToString());
    }

    private static void Collect(YamlValue node, List<YamlValue> found)
    {
        if (TemplateEach.Is(node) || TemplateEach.IsInclude(node))
        {
            found.Add(node);
            return;
        }

        foreach (var item in node.Items)
        {
            Collect(item, found);
        }

        foreach (var (_, value) in node.Entries)
        {
            Collect(value, found);
        }
    }
}
