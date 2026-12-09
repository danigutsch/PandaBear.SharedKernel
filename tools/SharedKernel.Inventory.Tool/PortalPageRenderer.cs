namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the family's link page from the portal catalog: sections in catalog order, a tile per tiled service, a link built from the host label and the domain, and no widget that could carry a credential.</summary>
internal static class PortalPageRenderer
{
    /// <summary>Renders the page.</summary>
    /// <param name="declaration">The declared header.</param>
    /// <param name="catalog">The validated catalog.</param>
    /// <param name="domain">The public domain.</param>
    /// <returns>The page with line feeds and a final line feed.</returns>
    internal static string Render(PortalDeclaration declaration, PortalCatalog catalog, string domain)
    {
        var lines = Comment(declaration.Header, string.Empty);
        lines.Add("---");
        var groups = new List<string>();
        foreach (var entry in catalog.Entries.Where(static entry => entry.Tile is not null))
        {
            if (!groups.Contains(entry.Group!, StringComparer.Ordinal))
            {
                groups.Add(entry.Group!);
            }
        }

        foreach (var (group, index) in groups.Select(static (group, index) => (group, index)))
        {
            if (index > 0)
            {
                lines.Add(string.Empty);
            }

            if (catalog.GroupNotes.TryGetValue(group, out var note))
            {
                lines.AddRange(Comment(note, string.Empty));
            }

            lines.Add($"- {YamlScalarStyle.Write(group)}:");
            foreach (var entry in catalog.Entries.Where(entry => entry.Tile is not null && entry.Group == group))
            {
                Tile(lines, entry, domain);
            }
        }

        return string.Join('\n', lines) + "\n";
    }

    private static void Tile(List<string> lines, PortalEntry entry, string domain)
    {
        if (entry.Note is not null)
        {
            lines.AddRange(Comment(entry.Note, "    "));
        }

        lines.Add($"    - {YamlScalarStyle.Write(entry.Tile!)}:");
        if (entry.Web)
        {
            lines.Add($"        href: {YamlScalarStyle.Write($"https://{entry.Host}.{domain}")}");
        }

        lines.Add($"        description: {YamlScalarStyle.Write(entry.Description!)}");
    }

    private static List<string> Comment(string text, string indent)
    {
        var trimmed = text.TrimEnd('\n');
        return trimmed.Length == 0 ? [] : [.. trimmed.Split('\n').Select(line => $"{indent}# {line}".TrimEnd())];
    }
}
