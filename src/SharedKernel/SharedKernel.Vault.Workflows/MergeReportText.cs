using System.Text;
using SharedKernel.InputNormalization;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Pipeline;

namespace SharedKernel.Vault.Workflows;

/// <summary>Builds the Markdown report of a merge.</summary>
internal static class MergeReportText
{
    /// <summary>Returns the vault report, followed by what an agent decided and what still needs a decision.</summary>
    /// <param name="result">Result of the merge.</param>
    /// <param name="pending">What needs a decision.</param>
    /// <param name="audit">What the agent decided, or <see langword="null"/> without an agent.</param>
    /// <returns>The Markdown text.</returns>
    public static string Create(PipelineResult result, PendingDecisions pending, AgentAudit? audit)
    {
        var builder = new StringBuilder(VaultReport.ToMarkdown(result));
        if (audit is not null)
        {
            AppendDecidedByAgent(builder, audit.Applied);
            if (audit.Rejected.Count > 0)
            {
                builder.Append("\n## Rejected by agent\n\n")
                    .Append("The agent decisions file rejects these pre-accepted findings, so each stays where it is.\n");
                AppendFindings(builder, audit.Rejected);
            }
        }

        if (!pending.IsEmpty)
        {
            AppendPending(builder, pending);
        }

        return builder.ToString();
    }

    private static void AppendPending(StringBuilder builder, PendingDecisions pending)
    {
        builder.Append("\n## Decisions needed\n\n")
            .Append("The merged vault is not written until these fields and findings are decided in the decisions file given with --decisions.\n");
        if (pending.Fields.Count > 0)
        {
            builder.Append("\n| Group | Field | Members |\n| --- | --- | --- |\n");
            foreach (UnresolvedConflict conflict in pending.Fields)
            {
                builder.Append("| `").Append(Cell(conflict.GroupKey)).Append("` | `").Append(Cell(conflict.FieldPath)).Append("` | ")
                    .AppendJoin(", ", conflict.MemberOriginKeys.Select((originKey, index) => "`" + Cell(originKey) + "` (" + Cell(conflict.MemberNames[index]) + ")"))
                    .Append(" |\n");
            }
        }

        if (pending.FindingCount > 0)
        {
            AppendFindings(builder, pending.Findings);
        }
    }

    private static void AppendFindings(StringBuilder builder, IReadOnlyList<ItemFindingDecisions> items)
    {
        builder.Append("\n| Item | Origin key | Finding |\n| --- | --- | --- |\n");
        foreach (ItemFindingDecisions item in items)
        {
            foreach (FindingChoice choice in item.Choices)
            {
                builder.Append("| ").Append(Cell(item.ItemName ?? string.Empty))
                    .Append(" | `").Append(Cell(item.OriginKey))
                    .Append("` | `").Append(Cell(choice.FindingId)).Append("` |\n");
            }
        }
    }

    // Every agent decision that took effect, so the user can check them before the import.
    private static void AppendDecidedByAgent(StringBuilder builder, MergeDecisions applied)
    {
        builder.Append("\n## Decided by agent\n\nThese decisions come from the agent decisions file; the decisions file overrides any of them it also decides.\n");
        if (applied.Groups.Count > 0)
        {
            AppendFieldChoices(builder, applied.Groups);
        }

        if (applied.Findings.Count > 0)
        {
            AppendFindingChoices(builder, applied.Findings);
        }

        if (applied.Groups.Count == 0 && applied.Findings.Count == 0)
        {
            builder.Append("\nNo agent decision took effect.\n");
        }
    }

    private static void AppendFieldChoices(StringBuilder builder, IReadOnlyList<GroupDecision> groups)
    {
        builder.Append("\n| Group | Field | Value of |\n| --- | --- | --- |\n");
        foreach (GroupDecision group in groups)
        {
            foreach (FieldChoice choice in group.Choices)
            {
                builder.Append("| `").Append(Cell(group.GroupKey)).Append("` | `").Append(Cell(choice.FieldPath))
                    .Append("` | `").Append(Cell(choice.OriginKey ?? string.Empty)).Append("` |\n");
            }
        }
    }

    private static void AppendFindingChoices(StringBuilder builder, IReadOnlyList<ItemFindingDecisions> items)
    {
        builder.Append("\n| Origin key | Finding | Decision |\n| --- | --- | --- |\n");
        foreach (ItemFindingDecisions item in items)
        {
            foreach (FindingChoice choice in item.Choices)
            {
                builder.Append("| `").Append(Cell(item.OriginKey)).Append("` | `").Append(Cell(choice.FindingId))
                    .Append("` | ").Append(choice.Decision == FindingDecision.Accepted ? "accepted" : "rejected").Append(" |\n");
            }
        }
    }

    private static string Cell(string text) => PrintableText.TableCell(text);
}
