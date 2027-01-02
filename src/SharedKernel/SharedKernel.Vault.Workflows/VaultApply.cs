using SharedKernel.InputNormalization;
using SharedKernel.Processes;
using SharedKernel.Vault.Bitwarden;
using SharedKernel.Vault.Catalog;
using SharedKernel.Vault.Formats;
using SharedKernel.Vault.Import;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Model;
using SharedKernel.Vault.Pipeline;

namespace SharedKernel.Vault.Workflows;

/// <summary>
/// Applies an edited catalog to the vault file it was made from and writes the result as a Bitwarden export. It writes
/// nothing while the catalog changes something it may not, or removes something without permission.
/// </summary>
public static class VaultApply
{
    private const string OutputFile = "output file";
    private const string CatalogFileName = "catalog file";

    /// <summary>Runs the apply.</summary>
    /// <param name="arguments">Files and options.</param>
    /// <param name="output">Receives the changes and the summary.</param>
    /// <param name="error">Receives warnings and problems.</param>
    /// <param name="prompts">Password prompts of the run.</param>
    /// <param name="ct">Cancels the apply.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No output file is given for a run that writes.</exception>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    public static int Run(ApplyArguments arguments, TextWriter output, TextWriter error, PasswordPrompts prompts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(prompts);
        if (!CanStart(arguments, prompts.IsInteractive, error))
        {
            return ToolExitCodes.NoResult;
        }

        CatalogDocument catalog = CatalogFile.Read(arguments.Catalog);
        if (!MatchesSource(catalog, arguments.Input, error))
        {
            return ToolExitCodes.NoResult;
        }

        MergeDecisions decisions = arguments.Decisions is { } decisionsPath ? DecisionsFile.Read(decisionsPath) : MergeDecisions.None;
        var pipeline = prompts.Environment.CreatePipeline();
        LoadedVault vault = pipeline.Load([arguments.Input], ct);
        foreach (string warning in vault.Warnings)
        {
            error.WriteLine("Warning: " + PrintableText.OneLine(warning));
        }

        CatalogApplyResult applied = CatalogApplier.Apply(vault, catalog, decisions);
        if (applied.Vault is not { } edited)
        {
            foreach (string problem in applied.Problems)
            {
                error.WriteLine("Error: " + PrintableText.OneLine(problem));
            }

            error.WriteLine("The vault was not written because the catalog changes what it may not.");
            return ToolExitCodes.NoResult;
        }

        return arguments.DryRun
            ? Preview(applied, edited, arguments.AllowRemovals, output, error)
            : Write(arguments, applied, edited, pipeline, output, error, ct);
    }

    private static bool CanStart(ApplyArguments arguments, bool isInteractive, TextWriter error)
    {
        string[] inputs = [arguments.Input];
        if (arguments.Output is { } output && !OutputFiles.CanWrite(output, OutputFile, inputs, [(arguments.Catalog, CatalogFileName)], arguments.Force, error))
        {
            return false;
        }

        // WHY: A dry run writes no export, so it asks no password for one.
        VaultFileFormat?[] formats = InputChecks.Detect(inputs, error);
        return formats[0] is not null
            && InputChecks.PasswordsCanBeAsked(inputs, formats, arguments.Plaintext || arguments.DryRun, "vault", isInteractive, error);
    }

    private static bool MatchesSource(CatalogDocument catalog, string input, TextWriter error)
    {
        CatalogSourceMatch sourceMatch = CatalogFile.CheckSource(catalog.Source, input);
        if (sourceMatch is CatalogSourceMatch.Match)
        {
            return true;
        }

        string inputName = Path.GetFileName(input);
        string message = sourceMatch is CatalogSourceMatch.FileNameMismatch
            ? $"The catalog was made from {catalog.Source.File}, not from {inputName}. Apply it to that file, or run catalog on {inputName}."
            : $"{inputName} changed after the catalog was made. Run catalog on it again and redo the edits in the new catalog.";
        error.WriteLine(PrintableText.OneLine(message));
        return false;
    }

    private static int Write(ApplyArguments arguments, CatalogApplyResult applied, VaultExport edited, VaultPipeline pipeline, TextWriter output, TextWriter error, CancellationToken ct)
    {
        if (!applied.CanWrite(arguments.AllowRemovals))
        {
            foreach (string removal in applied.Removals)
            {
                error.WriteLine("Error: " + Printable(removal));
            }

            error.WriteLine("The vault was not written because the catalog removes what apply keeps unless --allow-removals is given. Check the changes with --dry-run.");
            return ToolExitCodes.NoResult;
        }

        ct.ThrowIfCancellationRequested();
        string outputFile = arguments.Output ?? throw new InvalidOperationException("apply needs --output unless --dry-run is given.");
        VaultWriteResult written = pipeline.Write(edited, new PipelineOutput(outputFile, arguments.Plaintext, arguments.Force), [arguments.Input, arguments.Catalog], ct);
        if (!Reported(written, error))
        {
            return ToolExitCodes.NoResult;
        }

        // WHY: Named only once the vault is written, because they are uploaded after its import.
        foreach (VaultItem item in edited.Items)
        {
            foreach (AttachmentRef attachment in item.Attachments)
            {
                error.WriteLine(PrintableText.OneLine($"Warning: \"{item.Name}\": attachment \"{attachment.FileName}\" is not in the written vault, because Bitwarden JSON imports cannot carry files. Upload it by hand after the import."));
            }
        }

        CommandText.Count(output, "Items", edited.Items.Count);
        CommandText.Count(output, "Items changed", applied.ChangedItems);
        if (arguments.AllowRemovals)
        {
            CommandText.Count(output, "Removals", applied.Removals.Count);
        }

        string outputPath = PrintableText.OneLine(outputFile);
        output.WriteLine(arguments.Plaintext
            ? $"Wrote the vault to {outputPath} as unencrypted JSON. Delete it after the import."
            : $"Wrote the vault to {outputPath} as a password-protected export.");
        return ToolExitCodes.Success;
    }

    // Checks the edited vault as the real run writes it, in memory and unencrypted, and prints every change.
    private static int Preview(CatalogApplyResult applied, VaultExport edited, bool allowRemovals, TextWriter output, TextWriter error)
    {
        if (!Reported(BitwardenExportWriter.Instance.Write(edited), error))
        {
            return ToolExitCodes.NoResult;
        }

        if (applied.Changes.Count == 0)
        {
            output.WriteLine("Changes: none");
        }
        else
        {
            output.WriteLine("Changes:");
            foreach (string change in applied.Changes)
            {
                output.WriteLine("  " + Printable(change));
            }
        }

        if (applied.Removals.Count > 0)
        {
            output.WriteLine("Removals, which apply refuses without --allow-removals:");
            foreach (string removal in applied.Removals)
            {
                output.WriteLine("  " + Printable(removal));
            }
        }

        CommandText.Count(output, "Items changed", applied.ChangedItems);
        CommandText.Count(output, "Removals", applied.Removals.Count);
        output.WriteLine(applied.Removals.Count == 0 ? "The dry run wrote nothing."
            : allowRemovals ? "The dry run wrote nothing. Apply with --allow-removals makes them."
            : "The dry run wrote nothing. Apply refuses these removals without --allow-removals.");
        return ToolExitCodes.Success;
    }

    // Prints the writer's warnings and errors. Returns false when Bitwarden would reject the import.
    private static bool Reported(VaultWriteResult written, TextWriter error)
    {
        foreach (string warning in written.Warnings)
        {
            error.WriteLine("Warning: " + PrintableText.OneLine(warning));
        }

        if (written.Errors.Count == 0)
        {
            return true;
        }

        foreach (string writeError in written.Errors)
        {
            error.WriteLine("Error: " + PrintableText.OneLine(writeError));
        }

        error.WriteLine("The vault was not written because Bitwarden would reject the import.");
        return false;
    }

    // A change line names items, fields, folders, and addresses read from the vault or typed into the catalog. Control,
    // bidirectional, zero-width, and other format characters show visibly, so they cannot spoof a name on the terminal:
    // format characters are escaped as \uXXXX first, so they show by code point rather than as U+FFFD, and PrintableText
    // then neutralizes the rest, such as controls, other default ignorable code points, and unpaired surrogates.
    private static string Printable(string line) => PrintableText.OneLine(DecisionsFile.EscapeFormatCharacters(line));
}
