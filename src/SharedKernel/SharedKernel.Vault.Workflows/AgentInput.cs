using SharedKernel.InputNormalization;
using SharedKernel.Vault.Brief;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Pipeline;

namespace SharedKernel.Vault.Workflows;

/// <summary>The decisions an agent wrote and the brief it read, checked against each other.</summary>
/// <param name="DecisionsPath">Path of the agent decisions file.</param>
/// <param name="Decisions">Decisions of the agent.</param>
/// <param name="Brief">Brief the agent read.</param>
internal sealed record AgentInput(string DecisionsPath, MergeDecisions Decisions, BriefDocument Brief)
{
    /// <summary>Reads the decisions and the brief, and reports what does not fit.</summary>
    /// <param name="path">Agent decisions file.</param>
    /// <param name="arguments">Arguments of the merge, which name the brief.</param>
    /// <param name="error">Receives the problems.</param>
    /// <returns>The input, or <see langword="null"/> when the merge stops.</returns>
    /// <exception cref="FileNotFoundException">The agent decisions file does not exist.</exception>
    public static AgentInput? Read(string path, MergeArguments arguments, TextWriter error)
    {
        // WHY: Read once, before any password is asked, so the files checked are the files merged.
        MergeDecisions decisions = File.Exists(path)
            ? DecisionsFile.Read(path)
            : throw new FileNotFoundException($"The {MergeFiles.AgentDecisions} '{Path.GetFullPath(path)}' does not exist.");
        var agent = new AgentInput(path, decisions, BriefFile.Read(arguments.Brief!));
        bool sameInputs = agent.SameInputs(arguments, error);
        return agent.Report(AgentDecisions.Check(decisions, agent.Brief), "decides what an agent may not", error) && sameInputs ? agent : null;
    }

    /// <summary>Merges with the decisions of the agent, and reports why the merge stops otherwise.</summary>
    /// <param name="pipeline">Pipeline of the merge.</param>
    /// <param name="scanned">Scanned inputs.</param>
    /// <param name="request">Request with the decisions of the user.</param>
    /// <param name="error">Receives the problems.</param>
    /// <param name="ct">Cancels the merge.</param>
    /// <returns>The result and the combined decisions, or <see langword="null"/> when the merge stops.</returns>
    public (PipelineResult Result, MergeDecisions Decisions)? Merge(VaultPipeline pipeline, ScannedVault scanned, MergeRequest request, TextWriter error, CancellationToken ct)
    {
        var preview = AgentMergePreview.Evaluate(pipeline, scanned, request, Brief, Decisions, ct);
        if (preview.Result is { } merged && preview.Decisions is { } combined)
        {
            return (merged, combined);
        }

        string reason = preview.Failure switch
        {
            AgentMergeFailure.CurrentInputs => "no longer fits these inputs and decisions. Write a new brief with merge --brief and let the agent decide from it",
            AgentMergeFailure.ChangedMerge => "changes what the brief describes",
            AgentMergeFailure.InputFiles => "does not apply to these input files",
            _ => "decides what an agent may not",
        };
        Report(preview.Problems, reason, error);
        return null;
    }

    // The brief names each input, so a brief of other files is refused before any password is asked. It holds no hash of
    // them, so a brief of another version of a file is caught after the inputs are read, when its groups, fields, and
    // findings no longer fit.
    private bool SameInputs(MergeArguments arguments, TextWriter error)
    {
        string[] inputs = VaultMerge.BriefInputs(arguments);
        if (inputs.SequenceEqual(Brief.Inputs, StringComparer.Ordinal))
        {
            return true;
        }

        string briefPath = PrintableText.OneLine(arguments.Brief!);
        error.WriteLine(PrintableText.OneLine($"Error: {briefPath} was made from {string.Join(", ", Brief.Inputs)}, not from {string.Join(", ", inputs)}."));
        error.WriteLine("The merge stopped because the brief is not the brief of these inputs. Write a new brief with merge --brief and let the agent decide from it. Nothing was written.");
        return false;
    }

    // Prints each problem of the agent decisions file and says why the merge stopped.
    private bool Report(IReadOnlyList<string> problems, string reason, TextWriter error)
    {
        string fileName = Path.GetFileName(DecisionsPath);
        foreach (string problem in problems)
        {
            error.WriteLine("Error: " + PrintableText.OneLine(fileName + ": " + problem));
        }

        if (problems.Count > 0)
        {
            error.WriteLine(PrintableText.OneLine($"The merge stopped because the agent decisions file {reason}. Nothing was written."));
        }

        return problems.Count == 0;
    }
}
