namespace SharedKernel.Secrets.Sops;

/// <summary>Tries to decrypt a file with one identity and tells a non-matching identity apart from a run that failed for another reason.</summary>
/// <param name="runner">Runs the sops process.</param>
/// <param name="tool">Builds each sops request.</param>
internal sealed class SopsTrialRun(IToolRunner runner, ProcessSopsTool tool)
{
    // What sops prints (through age) when it read the file and the identity and the identity matches none of the recipients. Anything that
    // says the identity file, the header, or the file could not be read or parsed is not that verdict, even though sops uses the same first line.
    private const string NoMatchMarker = "identity did not match any of the recipients";
    private static readonly string[] BrokenRunMarkers = ["failed to load age identities", "failed to read header", "failed to parse", "Cannot decrypt MAC", "non-existent file"];

    /// <summary>Tries to decrypt the file and classifies the outcome.</summary>
    /// <param name="absoluteFile">The encrypted file.</param>
    /// <param name="identity">The age identity to try.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    internal async Task<SopsTrial> Run(string absoluteFile, AgeIdentityRef identity, CancellationToken cancellationToken)
    {
        var invalid = ToolRuns.CheckFileArgument(absoluteFile);
        if (invalid is not null)
        {
            return new SopsTrial(SopsTrialOutcome.Failed, invalid);
        }

        var directory = Directory.CreateTempSubdirectory("sops-");
        try
        {
            ToolResult run;
            try
            {
                run = await runner.Run(tool.Request(["decrypt", absoluteFile], identity, default, directory.FullName), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
            {
                return new SopsTrial(SopsTrialOutcome.Failed, $"sops could not run: {exception.Message}");
            }

            using (run)
            {
                if (run.ExitCode == 0)
                {
                    return new SopsTrial(SopsTrialOutcome.Decrypted, string.Empty);
                }

                var matched = run.StandardError.Contains(NoMatchMarker, StringComparison.Ordinal)
                    && !BrokenRunMarkers.Any(marker => run.StandardError.Contains(marker, StringComparison.Ordinal));
                return new SopsTrial(matched ? SopsTrialOutcome.NoMatchingIdentity : SopsTrialOutcome.Failed, run.Describe("sops"));
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
