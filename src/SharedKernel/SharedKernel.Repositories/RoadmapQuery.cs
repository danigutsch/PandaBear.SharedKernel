using System.Globalization;
using SharedKernel.InputNormalization;

namespace SharedKernel.Repositories;

/// <summary>Answers the named questions about the open items of a roadmap as text lines.</summary>
public static class RoadmapQuery
{
    private const decimal ParetoFraction = 0.2m;

    /// <summary>Gets the names of the queries.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        "next-priority",
        "next-unblocked",
        "next-work",
        "next-blockers",
        "next-enablers",
        "low-hanging-fruit",
        "pareto",
        "blocking-overview",
        "tags",
        "labels",
        "blockers-of",
        "by-tag",
        "by-label",
    ];

    /// <summary>Writes the answer to a query.</summary>
    /// <param name="project">The roadmap.</param>
    /// <param name="query">One of <see cref="Names"/>.</param>
    /// <param name="value">The item ID, tag or label that <c>blockers-of</c>, <c>by-tag</c> and <c>by-label</c> need.</param>
    /// <param name="type">The only item type to list, or <see langword="null"/> for every type.</param>
    /// <param name="limit">The most items to list.</param>
    /// <param name="output">Receives the answer.</param>
    /// <exception cref="InvalidOperationException">The roadmap has no item with the given ID.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The query is unknown.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static void Write(RoadmapProject project, string query, string? value, string? type, int limit, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(output);
        switch (query)
        {
            case "next-priority":
                WriteItems(output, project.OpenItems(type).OrderByPriority().Take(limit));
                return;

            case "next-unblocked":
                WriteItems(output, project.OpenItems(type).Where(project.IsUnblocked).OrderByPriority().Take(limit));
                return;

            case "next-work":
                var openItems = project.OpenItems();
                var blockerIdsWithOpenDependents = openItems.SelectMany(item => item.BlockedBy).ToHashSet(StringComparer.Ordinal);
                WriteItems(
                    output,
                    openItems
                        .Where(item => (type is null || string.Equals(item.Type, type, StringComparison.Ordinal)) && project.IsUnblocked(item))
                        .OrderByDescending(candidate => blockerIdsWithOpenDependents.Contains(candidate.Id))
                        .ThenBy(item => item.Order)
                        .ThenByDescending(item => item.Score)
                        .ThenBy(item => item.Id, StringComparer.Ordinal)
                        .Take(limit));
                return;

            case "blockers-of":
                var itemId = project.Items.FirstOrDefault(item => string.Equals(item.Id, value, StringComparison.Ordinal))?.Id
                    ?? throw new InvalidOperationException($"Unknown roadmap item id: {value}");
                WriteItems(output, project.BlockersOf(itemId).OrderByPriority().Take(limit));
                return;

            case "next-blockers":
                WriteItems(output, project.OpenItems(type).Where(item => item.Type == "blocker" || item.Blocks.Count > 0).OrderByDescending(item => item.Blocks.Count).ThenBy(item => item.Order).ThenBy(item => item.Id, StringComparer.Ordinal).Take(limit));
                return;

            case "next-enablers":
                WriteItems(output, project.OpenItems("enabler").Where(project.IsUnblocked).OrderByPriority().Take(limit));
                return;

            case "low-hanging-fruit":
                WriteItems(output, project.OpenItems(type).Where(project.IsUnblocked).OrderBy(item => item.Effort).ThenByDescending(item => item.Score).ThenBy(item => item.Order).ThenBy(item => item.Id, StringComparer.Ordinal).Take(limit));
                return;

            case "pareto":
                var unblockedOpenItems = project.OpenItems(type).Where(project.IsUnblocked).ToArray();
                var paretoLimit = Math.Max(1, (int)Math.Ceiling(unblockedOpenItems.Length * ParetoFraction));
                WriteItems(output, unblockedOpenItems.OrderByDescending(item => item.Score).ThenBy(item => item.Effort).ThenBy(item => item.Order).ThenBy(item => item.Id, StringComparer.Ordinal).Take(Math.Min(limit, paretoLimit)));
                return;

            case "blocking-overview":
                WriteBlockingOverview(output, project.OpenItems(type).OrderByPriority(), project);
                return;

            case "tags":
                WriteCounts(output, project.TagCounts());
                return;

            case "labels":
                WriteCounts(output, project.LabelCounts());
                return;

            case "by-tag":
                WriteItems(output, project.OpenItems(type).Where(item => item.Tags.Contains(value, StringComparer.Ordinal)).OrderByPriority().Take(limit));
                return;

            case "by-label":
                WriteItems(output, project.OpenItems(type).Where(item => item.Labels.Contains(value, StringComparer.Ordinal)).OrderByPriority().Take(limit));
                return;

            default:
                throw new ArgumentOutOfRangeException(nameof(query), query, "Unknown roadmap query.");
        }
    }

    private static void WriteItems(TextWriter output, IEnumerable<RoadmapItemSnapshot> items)
    {
        var count = 0;
        foreach (var item in items)
        {
            var id = ControlCharacters.Escape(item.Id);
            var type = ControlCharacters.Escape(item.Type);
            var status = ControlCharacters.Escape(item.Status);
            var title = ControlCharacters.Escape(item.Title);
            output.WriteLine(item.IsTriaged
                ? $"{id} | {type} | {status} | order {item.Order?.ToString(CultureInfo.InvariantCulture)} | score {item.Score?.ToString("0.##", CultureInfo.InvariantCulture)} | {title}"
                : $"{id} | {type} | {status} | untriaged | {title}");
            count++;
        }

        if (count == 0)
        {
            output.WriteLine("No matching roadmap items.");
        }
    }

    private static void WriteCounts(TextWriter output, IEnumerable<KeyValuePair<string, int>> counts)
    {
        var count = 0;
        foreach (var item in counts)
        {
            output.WriteLine($"{ControlCharacters.Escape(item.Key)} | {item.Value.ToString(CultureInfo.InvariantCulture)}");
            count++;
        }

        if (count == 0)
        {
            output.WriteLine("No matching values.");
        }
    }

    private static void WriteBlockingOverview(TextWriter output, IEnumerable<RoadmapItemSnapshot> items, RoadmapProject project)
    {
        var count = 0;
        var blockedItems = items
            .Select(item => new
            {
                Item = item,
                Blockers = project.BlockersOf(item.Id).Where(blocker => !project.IsClosed(blocker)).Select(blocker => blocker.Id).ToArray()
            })
            .Where(item => item.Blockers.Length > 0);

        foreach (var item in blockedItems)
        {
            output.WriteLine($"{ControlCharacters.Escape(item.Item.Id)} blocked by {string.Join(", ", item.Blockers.Select(ControlCharacters.Escape))}");
            count++;
        }

        if (count == 0)
        {
            output.WriteLine("No blocked roadmap items.");
        }
    }
}
