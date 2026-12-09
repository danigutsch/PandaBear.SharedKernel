namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the per-platform coverage page from the client catalog: a table per status, the declared gaps, and every install route.</summary>
internal static class ClientMatrixRenderer
{
    private const string Dash = "—";

    /// <summary>Renders the page.</summary>
    /// <param name="declaration">The declared header and machine names.</param>
    /// <param name="catalog">The validated catalog.</param>
    /// <param name="placement">Where services run, to mark services that also have a standby.</param>
    /// <returns>The page with line feeds and a final line feed.</returns>
    internal static string Render(ClientMatrixDeclaration declaration, ClientCatalog catalog, ClientPlacement placement)
    {
        var live = catalog.Entries.Where(static entry => !entry.Planned).ToArray();
        var planned = catalog.Entries.Where(static entry => entry.Planned).ToArray();
        var lines = new List<string> { declaration.Header.TrimEnd('\n'), string.Empty };
        lines.AddRange(Table(live, declaration, placement));
        lines.AddRange(["", "## Declared gaps", "", "Why a cell above is empty. A gap is a decision, so it is either accepted or it is an issue — never a blank."]);
        lines.AddRange(GapLines(live));
        if (planned.Length > 0)
        {
            lines.AddRange(["", "## Planned", "", "Not published yet. The client column is part of the decision: where no server ships a first-party app, the app available per platform is what picks the server.", string.Empty]);
            lines.AddRange(Table(planned, declaration, placement));
            lines.AddRange(GapLines(planned));
        }

        lines.AddRange(["", "## Install routes", ""]);
        lines.AddRange(InstallLines(catalog.Entries));
        return string.Join('\n', lines) + "\n";
    }

    private static List<string> Table(ClientEntry[] entries, ClientMatrixDeclaration declaration, ClientPlacement placement)
    {
        var spoken = entries.SelectMany(static entry => entry.Covered.Union(entry.Gaps.Keys)).ToHashSet(StringComparer.Ordinal);
        var columns = ClientVocabulary.Platforms.Where(spoken.Contains).ToArray();
        var lines = new List<string>
        {
            "| Service | Runs on | " + string.Join(" | ", columns.Select(static platform => ClientVocabulary.Labels[platform])) + " |",
            "| --- | --- |" + string.Concat(Enumerable.Repeat(" --- |", columns.Length))
        };
        foreach (var entry in entries)
        {
            var host = MarkdownCell.Escape(declaration.Hosts[entry.Host]);
            var runsOn = entry.App is { } app && placement.Apps.Contains(app) && placement.Standby.Contains(app) ? $"{host} + standby" : host;
            lines.Add("| " + string.Join(" | ", [MarkdownCell.Escape(entry.Label), runsOn, .. columns.Select(platform => Cell(entry, platform))]) + " |");
        }

        return lines;
    }

    private static string Cell(ClientEntry entry, string platform)
    {
        var matching = entry.Clients.Where(client => client.Installs.ContainsKey(platform)).OrderBy(static client => client.Role != "primary").ToArray();
        return matching.Length == 0 ? Dash : string.Join("<br>", matching.Select(client => $"{MarkdownCell.Escape(client.Name)} <sup>{client.Installs[platform].Channel}</sup>"));
    }

    private static List<string> GapLines(ClientEntry[] entries)
    {
        var lines = new List<string>();
        foreach (var entry in entries.Where(static entry => entry.Gaps.Count > 0))
        {
            lines.AddRange(["", $"**{MarkdownCell.Escape(entry.Label)}**", string.Empty]);
            lines.AddRange(ClientVocabulary.Platforms.Where(entry.Gaps.ContainsKey).Select(platform => $"- {ClientVocabulary.Labels[platform]}: {entry.Gaps[platform]}"));
        }

        return lines;
    }

    private static List<string> InstallLines(IReadOnlyList<ClientEntry> entries)
    {
        var lines = new List<string> { "| Service | App | Role | Platform | Channel | Reference |", "| --- |" + string.Concat(Enumerable.Repeat(" --- |", 5)) };
        foreach (var entry in entries)
        {
            foreach (var client in entry.Clients)
            {
                foreach (var platform in ClientVocabulary.Platforms.Where(client.Installs.ContainsKey))
                {
                    var install = client.Installs[platform];
                    var reference = install.Reference is { } text ? $"`{text}`" : Dash;
                    lines.Add($"| {MarkdownCell.Escape(entry.Label)} | [{MarkdownCell.Escape(client.Name)}]({client.Upstream}) | {client.Role} | {ClientVocabulary.Labels[platform]} | {install.Channel} | {reference} |");
                }
            }
        }

        return lines;
    }
}
