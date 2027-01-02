using System.Globalization;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;
using SharedKernel.Vault.Formats;
using SharedKernel.Vault.Import;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Model;
using SharedKernel.Vault.Pipeline;
using SharedKernel.Vault.Workflows;

namespace SharedKernel.Vault.Review;

/// <summary>Prepares a terminal review of vault exports and reports its outcome.</summary>
public static class VaultReview
{
    private const string OutputFile = "output file";
    private const string DecisionsFileName = "decisions file";

    /// <summary>Checks the files, asks for the input passwords and scans the inputs.</summary>
    /// <param name="arguments">Files and options.</param>
    /// <param name="prompts">Password prompts of the run.</param>
    /// <param name="error">Receives warnings and problems.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The review state, or the exit code when the review cannot start.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public static (int ExitCode, ReviewWorkspace? Workspace) Prepare(ReviewArguments arguments, PasswordPrompts prompts, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(prompts);
        ArgumentNullException.ThrowIfNull(error);
        if (!CanWriteFiles(arguments, error))
        {
            return (ToolExitCodes.NoResult, null);
        }

        VaultFileFormat?[] formats = InputChecks.Detect(arguments.Inputs, error);
        if (Array.IndexOf(formats, null) >= 0 || !InputChecks.PasswordsCanBeAsked(arguments.Inputs, formats, prompts.IsInteractive, error))
        {
            return (ToolExitCodes.NoResult, null);
        }

        MergeDecisions decisions = arguments.Decisions is { } decisionsPath ? DecisionsFile.Read(decisionsPath) : MergeDecisions.None;
        ScannedVault scanned = VaultPipeline.Scan(prompts.Environment.CreatePipeline().Load(arguments.Inputs, ct), ct);
        PipelineOutput? output = arguments.Output is { } outputPath ? new PipelineOutput(outputPath, arguments.Plaintext, arguments.Force) : null;
        var workspace = new ReviewWorkspace(prompts.Environment, scanned, decisions, new ReviewFiles(arguments.Decisions, output));
        var session = workspace.Session;

        // WHY: Shown before the UI takes over the screen, so they are on the terminal again after the review ends.
        foreach (string warning in session.Result.ReadWarnings)
        {
            error.WriteLine("Warning: " + PrintableText.OneLine(warning));
        }

        foreach (string warning in UnmatchedDecisions.Find(session.Decisions, session.Result))
        {
            error.WriteLine("Warning: " + PrintableText.OneLine(warning));
        }

        return (ToolExitCodes.Success, workspace);
    }

    private static bool CanWriteFiles(ReviewArguments arguments, TextWriter error)
    {
        bool canWrite = true;
        (string Path, string Name)[] others = [];
        if (arguments.Output is { } output)
        {
            canWrite &= OutputFiles.CanWrite(output, OutputFile, arguments.Inputs, [], arguments.Force, error);
            others = [(output, OutputFile)];
        }

        if (arguments.Decisions is { } decisions)
        {
            canWrite &= OutputFiles.CanWrite(decisions, DecisionsFileName, arguments.Inputs, others, replaceExisting: true, error);
        }

        return canWrite;
    }

    /// <summary>Writes what the review saved and wrote, and what is left to do.</summary>
    /// <param name="output">Receives the summary.</param>
    /// <param name="error">Receives warnings.</param>
    /// <param name="workspace">State of the finished review.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static void Summarize(TextWriter output, TextWriter error, ReviewWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(workspace);

        // WHY: The review writes no report, so the summary also names what the report of merge lists: the attachments to upload
        // after the import, the writer's warnings, and the accepted findings that placement could not move. They come from
        // the merge that wrote the vault, because that file is the one to import, or from the latest merge.
        var session = workspace.Session;
        PipelineResult result = session.WriteResult ?? session.Result;
        foreach (string warning in result.WriteWarnings)
        {
            error.WriteLine("Warning: " + PrintableText.OneLine(warning));
        }

        foreach (PlacementProblem problem in result.PlacementProblems)
        {
            error.WriteLine("Warning: \"" + PrintableText.OneLine(problem.ItemName) + "\": " + PrintableText.OneLine(problem.Problem));
        }

        if (session.Saved && workspace.Files.DecisionsPath is { } saved)
        {
            output.WriteLine("Saved the decisions to " + PrintableText.OneLine(saved) + ".");
        }

        if (session.Written && workspace.Files.Output is { } written)
        {
            string writtenPath = PrintableText.OneLine(written.Path);
            output.WriteLine(written.Plaintext
                ? "Wrote the merged vault to " + writtenPath + " as unencrypted JSON. Delete it after the import."
                : "Wrote the merged vault to " + writtenPath + " as a password-protected export.");
        }

        CommandText.Count(output, "Fields that need a decision", session.Pending.Fields.Count);
        CommandText.Count(output, "Findings that need a decision", session.Pending.FindingCount);
        CommandText.Count(output, "Attachments to upload after the import", result.AttachmentUploadCount);
        if (session.Written)
        {
            foreach (ManualAttachment attachment in result.ManualAttachments)
            {
                output.WriteLine("  " + Describe(attachment));
            }

            foreach (UnassignedAttachmentFolder folder in result.UnassignedAttachmentFolders)
            {
                foreach (AttachmentRef file in folder.Files)
                {
                    output.WriteLine("  " + Describe(folder, file));
                }
            }
        }

        if (session.IsDirty)
        {
            error.WriteLine("Decisions changed since the last save were not saved.");
        }
    }

    // Names the file and where to find it, as the attachments table of the merge report does.
    private static string Describe(ManualAttachment attachment)
    {
        string file = PrintableText.OneLine(attachment.ItemName) + ": " + PrintableText.OneLine(attachment.FileName);
        return attachment.ArchivePath is { } archivePath
            ? file + ", in " + PrintableText.OneLine(attachment.SourceFile) + " at " + PrintableText.OneLine(archivePath)
            : file + ", not included in " + PrintableText.OneLine(attachment.SourceFile) + "; download it from the source vault";
    }

    // Names a file of a Bitwarden zip whose item is unknown and where to find it, as the table of unassigned folders in the
    // merge report does.
    private static string Describe(UnassignedAttachmentFolder folder, AttachmentRef file)
    {
        string location = PrintableText.OneLine(file.FileName) + ", in " + PrintableText.OneLine(folder.SourceFile) + " at " + PrintableText.OneLine(file.SourcePath ?? file.FileName);
        return folder.MatchingItemCount == 0
            ? location + "; its folder matches no item, so upload it to the item it belongs to"
            : location + string.Create(CultureInfo.InvariantCulture, $"; its folder matches {folder.MatchingItemCount} items, so upload it to the one it belongs to");
    }
}
