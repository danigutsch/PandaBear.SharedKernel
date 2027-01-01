namespace SharedKernel.Vault.Workflows;

/// <summary>Checks the files of a merge before it does any work.</summary>
internal static class MergeFiles
{
    /// <summary>What messages call the agent decisions file.</summary>
    public const string AgentDecisions = "agent decisions file";

    private const string OutputFile = "output file";
    private const string DecisionsFileName = "decisions file";
    private const string ReportFileName = "report file";
    private const string BriefFileName = "brief file";

    /// <summary>Checks each file against the inputs and the files checked before it, so no two of them are one file.</summary>
    /// <param name="arguments">Arguments of the merge.</param>
    /// <param name="error">Receives the problems.</param>
    /// <returns><see langword="true"/> when every file can be written.</returns>
    public static bool CanWrite(MergeArguments arguments, TextWriter error)
    {
        // WHY: With agent decisions, the brief and the agent's file are read, never written.
        List<(string Path, string Name)> written = arguments.AgentDecisions is { } agentPath
            ? [(agentPath, AgentDecisions), (arguments.Brief!, BriefFileName)]
            : [];
        bool canWrite = OutputFiles.CanWrite(arguments.Output, OutputFile, arguments.Inputs, [.. written], arguments.Force, error);
        written.Add((arguments.Output, OutputFile));
        if (arguments.Decisions is { } decisionsPath)
        {
            canWrite &= OutputFiles.CanWrite(decisionsPath, DecisionsFileName, arguments.Inputs, [.. written], replaceExisting: true, error);
            written.Add((decisionsPath, DecisionsFileName));
        }

        if (arguments.Report is { } reportPath)
        {
            canWrite &= OutputFiles.CanWriteReport(reportPath, arguments.Inputs, [.. written], error);
            written.Add((reportPath, ReportFileName));
        }

        if (arguments.Brief is { } briefPath && arguments.AgentDecisions is null)
        {
            canWrite &= OutputFiles.CanWriteBrief(briefPath, arguments.Inputs, [.. written], error);
        }

        return canWrite;
    }
}
