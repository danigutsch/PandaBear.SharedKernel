using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the PostgreSQL major of each counterpart from a catalog whose layout the declaration names. The major is the first run of decimal digits in the selector's value.</summary>
internal static class ImageCatalogMajors
{
    /// <summary>Returns the major per app name.</summary>
    /// <param name="text">The text of the catalog.</param>
    /// <param name="catalog">The declared layout.</param>
    /// <exception cref="FormatException">The text is not one YAML document the in-house reader reads, or a selector holds no usable number.</exception>
    internal static Dictionary<string, int> Read(string text, ImageCatalog catalog)
    {
        var majors = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var app in ComposeYaml.Get(ComposeYaml.Parse(text), catalog.List)?.Items ?? [])
        {
            if (ComposeYaml.Get(app, catalog.Name) is not { Kind: YamlValueKind.Scalar } name || ComposeYaml.Get(app, catalog.Sections) is not { Kind: YamlValueKind.Mapping } sections)
            {
                continue;
            }

            foreach (var (_, section) in sections.Entries)
            {
                if (ComposeYaml.Get(section, catalog.Selector) is { Kind: YamlValueKind.Scalar } selector)
                {
                    majors[name.Text] = Major(selector.Text) ?? throw new FormatException($"The catalog selector of app '{name.Text}' holds no number of one to four digits.");
                }
            }
        }

        return majors;
    }

    private static int? Major(string selector)
    {
        var start = selector.AsSpan().IndexOfAnyInRange('0', '9');
        if (start < 0)
        {
            return null;
        }

        var run = selector.AsSpan(start);
        var length = run.IndexOfAnyExceptInRange('0', '9');
        run = length < 0 ? run : run[..length];
        return run.Length <= 4 ? int.Parse(run, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture) : null;
    }
}
