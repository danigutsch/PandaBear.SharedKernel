using SharedKernel.Processes;
using SharedKernel.Vault.Brief;
using SharedKernel.Vault.Import;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Pipeline;

namespace SharedKernel.Vault.Workflows;

/// <summary>
/// Merges vault exports into one Bitwarden export. While a field or a proposed finding needs a decision, it writes no
/// vault, adds pending entries to the decisions file, and returns <see cref="DecisionsNeeded"/>.
/// </summary>
public static class VaultMerge
{
    /// <summary>Fields or findings need a decision, so the merged vault was not written. No other workflow has this code.</summary>
    public const int DecisionsNeeded = 3;

    /// <summary>Runs the merge.</summary>
    /// <param name="arguments">Files and options.</param>
    /// <param name="output">Receives the summary.</param>
    /// <param name="error">Receives warnings and problems.</param>
    /// <param name="prompts">Password prompts of the run.</param>
    /// <param name="ct">Cancels the merge.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    public static int Run(MergeArguments arguments, TextWriter output, TextWriter error, PasswordPrompts prompts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(prompts);
        if (!CanStart(arguments, prompts.IsInteractive, error))
        {
            return ToolExitCodes.NoResult;
        }

        MergeDecisions decisions = arguments.Decisions is { } decisionsPath ? DecisionsFile.Read(decisionsPath) : MergeDecisions.None;
        AgentInput? agent = arguments.AgentDecisions is { } agentPath ? AgentInput.Read(agentPath, arguments, error) : null;
        if (agent is null && arguments.AgentDecisions is not null)
        {
            return ToolExitCodes.NoResult;
        }

        var pipeline = prompts.Environment.CreatePipeline();
        ScannedVault scanned = VaultPipeline.Scan(pipeline.Load(arguments.Inputs, ct), ct);
        var request = new MergeRequest { Policy = arguments.Policy, Decisions = decisions };

        // WHY: The first merge requests no output, so the new export password is asked only when the vault will be written. The
        // last merge writes the vault once nothing is pending. Every merge uses the same scanned vault, so each input is read
        // and each password asked once.
        PipelineResult result;
        if (agent is not null)
        {
            if (agent.Merge(pipeline, scanned, request, error, ct) is not { } merged)
            {
                return ToolExitCodes.NoResult;
            }

            result = merged.Result;
            request = request with
            {
                Decisions = merged.Decisions
            };
        }
        else
        {
            result = pipeline.Merge(scanned, request, ct);
            if (arguments.Brief is { } briefPath)
            {
                // WHY: Written before the vault, so a brief that cannot be written stops the merge before anything else is written.
                ct.ThrowIfCancellationRequested();
                BriefFile.Write(briefPath, BriefBuilder.Build(BriefInputs(arguments), scanned, result, decisions), ct);
            }
        }

        if (PendingDecisions.Find(result, request.Decisions).IsEmpty && !result.HasWriteErrors)
        {
            result = pipeline.Merge(scanned, request with
            {
                Output = MergeOutcome.RequestedOutput(arguments)
            }, ct);
        }

        return MergeOutcome.Finish(arguments, decisions, agent?.Decisions, result, output, error, ct);
    }

    /// <summary>Returns the input names that a brief of this merge holds.</summary>
    /// <param name="arguments">Arguments of the merge.</param>
    /// <returns>The file names, in order.</returns>
    internal static string[] BriefInputs(MergeArguments arguments) => [.. arguments.Inputs.Select(Path.GetFileName).OfType<string>()];

    private static bool CanStart(MergeArguments arguments, bool isInteractive, TextWriter error)
    {
        if (!MergeFiles.CanWrite(arguments, error))
        {
            return false;
        }

        VaultFileFormat?[] formats = InputChecks.Detect(arguments.Inputs, error);
        return Array.IndexOf(formats, null) < 0
            && InputChecks.PasswordsCanBeAsked(arguments.Inputs, formats, arguments.Plaintext, "merged vault", isInteractive, error);
    }
}
