using System.Globalization;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Vault.Brief;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Pipeline;

namespace SharedKernel.Vault.Workflows;

/// <summary>Reports the outcome of a merge and returns its exit code.</summary>
internal static class MergeOutcome
{
    // The decisions file gets pending entries for what the user's and the agent's decisions leave undecided. The agent's
    // decisions are never copied into it.
    /// <summary>Writes the pending decisions, the summary and the report of a merge.</summary>
    /// <returns>The exit code.</returns>
    public static int Finish(MergeArguments arguments, MergeDecisions decisions, MergeDecisions? agent, PipelineResult result, TextWriter output, TextWriter error, CancellationToken ct)
    {
        MergeDecisions applied = agent is null ? decisions : AgentDecisions.Combine(decisions, agent);
        IEnumerable<string> agentWarnings = agent is null ? [] : UnmatchedDecisions.Find(agent, result).Select(warning => Path.GetFileName(arguments.AgentDecisions!) + ": " + warning);
        foreach (string warning in result.ReadWarnings.Concat(result.WriteWarnings).Concat(UnmatchedDecisions.Find(decisions, result)).Concat(agentWarnings))
        {
            error.WriteLine("Warning: " + PrintableText.OneLine(warning));
        }

        AgentAudit? audit = agent is null ? null : new AgentAudit(decisions, agent, result);
        PendingDecisions pending = result.OutputWritten ? PendingDecisions.None : PendingDecisions.Find(result, applied);
        if (!pending.IsEmpty && arguments.Decisions is { } decisionsPath)
        {
            ct.ThrowIfCancellationRequested();
            DecisionsFile.Write(decisionsPath, decisions.WithPending(pending.Fields, pending.Findings));
        }

        WriteSummary(output, result, pending, audit);
        int exitCode;
        if (result.OutputWritten)
        {
            // WHY: Said before the report is written, so a report that cannot be written never hides the written vault.
            string outputPath = PrintableText.OneLine(arguments.Output);
            output.WriteLine(arguments.Plaintext
                ? $"Wrote the merged vault to {outputPath} as unencrypted JSON. Delete it after the import."
                : $"Wrote the merged vault to {outputPath} as a password-protected export.");
            exitCode = ToolExitCodes.Success;
        }
        else
        {
            exitCode = NotWritten(arguments, result, pending, error);
        }

        if (arguments.Brief is { } briefPath && arguments.AgentDecisions is null)
        {
            output.WriteLine("Brief: " + PrintableText.OneLine(briefPath));
        }

        if (arguments.Report is { } reportPath)
        {
            try
            {
                SecureFile.WriteAllText(reportPath, MergeReportText.Create(result with
                {
                    Output = RequestedOutput(arguments)
                }, pending, audit), overwrite: true, ct);
            }
            catch (Exception exception) when (result.OutputWritten && InputChecks.IsFileProblem(exception))
            {
                error.WriteLine(PrintableText.OneLine($"The merged vault was written to {arguments.Output}, but the report was not written: {exception.Message}"));
                return ToolExitCodes.Failed;
            }

            output.WriteLine("Report: " + PrintableText.OneLine(reportPath));
        }

        return exitCode;
    }

    // Says why the merged vault is not written and returns the exit code. Writer errors decide it: no decision fixes
    // them, and fixing an input can change what needs a decision.
    private static int NotWritten(MergeArguments arguments, PipelineResult result, PendingDecisions pending, TextWriter error)
    {
        foreach (string writeError in result.WriteErrors)
        {
            error.WriteLine("Error: " + PrintableText.OneLine(writeError));
        }

        if (!pending.IsEmpty)
        {
            error.WriteLine(PendingMessage(pending, arguments.Decisions));
        }

        error.WriteLine(result.HasWriteErrors ? "The merged vault was not written because Bitwarden would reject the import." : "The merged vault was not written.");
        return result.HasWriteErrors ? ToolExitCodes.NoResult : VaultMerge.DecisionsNeeded;
    }

    /// <summary>Returns the output that a merge asks for.</summary>
    /// <param name="arguments">Arguments of the merge.</param>
    /// <returns>The output.</returns>
    public static PipelineOutput RequestedOutput(MergeArguments arguments) => new(arguments.Output, arguments.Plaintext, arguments.Force);

    private static void WriteSummary(TextWriter output, PipelineResult result, PendingDecisions pending, AgentAudit? audit)
    {
        CommandText.Count(output, "Items in the merged vault", result.Merged.Items.Count);
        CommandText.Count(output, "Merged groups", result.MergeReport.MergedItems);
        CommandText.Count(output, "Conflicts resolved by the policy", result.MergeReport.AutoResolvedConflicts);
        CommandText.Count(output, "Fields that need a decision", pending.Fields.Count);
        CommandText.Count(output, "Secret findings", result.Findings.Sum(item => item.Findings.Count));
        CommandText.Count(output, "  Applied", result.Findings.Sum(item => item.AcceptedFindingIds.Count));
        CommandText.Count(output, "  Need a decision", pending.FindingCount);
        if (audit is not null)
        {
            CommandText.Count(output, "  Rejected by agent", audit.Rejected.Sum(item => item.Choices.Count));
        }

        CommandText.Count(output, "Password issues", result.PasswordHealth.Issues.Count);
        CommandText.Count(output, "Attachments to upload after the import", result.AttachmentUploadCount);
        if (audit is null)
        {
            return;
        }

        CommandText.Count(output, "Agent decisions applied", audit.AppliedCount);
        CommandText.Count(output, "Agent decisions the decisions file overrides", audit.OverriddenCount);
        foreach (ItemFindingDecisions item in audit.Rejected)
        {
            foreach (FindingChoice choice in item.Choices)
            {
                output.WriteLine(PrintableText.OneLine($"Rejected by agent: {choice.FindingId} of {item.OriginKey} ({item.ItemName})"));
            }
        }
    }

    private static string PendingMessage(PendingDecisions pending, string? decisionsPath)
    {
        string counts = string.Create(CultureInfo.InvariantCulture, $"{pending.Fields.Count} field(s) and {pending.FindingCount} finding(s) need a decision.");
        return decisionsPath is null
            ? counts + " Run the merge again with --decisions <file> to write a pending entry for each to that file."
            : counts + " Pending entries are in " + PrintableText.OneLine(decisionsPath) + "; replace each with a decision and run the merge again.";
    }
}
