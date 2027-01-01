using System.Text;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>
/// Produces a new version of an encrypted file with sops: new recipients, a new data key, or an edited document. Each
/// operation reads the file and its rule, refuses a weakened file, checks that the new version carries exactly the rule's
/// recipients with nothing weakened, and replaces the file only when it is unchanged since it was read.
/// </summary>
internal static class RewriteOperation
{
    /// <summary>Makes the file's recipients exactly its rule's, keeping the data key.</summary>
    /// <exception cref="InvalidOperationException">The request is invalid or refused, or sops failed.</exception>
    public static async Task<int> UpdateRecipients(string root, SecretsPrograms programs, UpdateRecipientsSettings settings, TextWriter output, CancellationToken ct)
    {
        var target = await RewriteTarget.Read(root, programs, settings.File, ct).ConfigureAwait(false);
        target.RefuseWeakened();
        if (target.Verification.IsExact)
        {
            await EscapedOutput.Line(output, $"{target.Path}: labels already consistent with the rule; nothing to update.", ct).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        await ReportChanges(output, target, ct).ConfigureAwait(false);
        if (!settings.Force)
        {
            await EscapedOutput.Line(output, "Preview: nothing was written. Run again with --force to update the recipients.", ct).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        var identity = Identity(settings.IdentityPath);
        var updated = await programs.Sops().UpdateKeys(target.Bytes, target.Format, identity, target.Rule.Recipients, ct).ConfigureAwait(false);
        await target.Replace(updated.IsSuccess ? updated.Value : throw Failed(updated.ErrorDetails?.Detail), ct).ConfigureAwait(false);
        await EscapedOutput.Line(output, $"{target.Path}: recipients updated; the data key is unchanged.", ct).ConfigureAwait(false);
        if (target.Verification.Unexpected.Count > 0 || target.Verification.OtherKeyTypes.Count > 0)
        {
            await EscapedOutput.Line(output, $"A removed key holder may already know the data key from an earlier version; run 'rotate {target.Path}' to replace it.", ct).ConfigureAwait(false);
        }

        return ToolExitCodes.Success;
    }

    /// <summary>Encrypts the file with a new data key for exactly its rule's recipients.</summary>
    /// <exception cref="InvalidOperationException">The request is invalid or refused, or sops failed.</exception>
    public static async Task<int> Rotate(string root, SecretsPrograms programs, RotateSettings settings, TextWriter output, CancellationToken ct)
    {
        var target = await RewriteTarget.Read(root, programs, settings.File, ct).ConfigureAwait(false);
        target.RefuseWeakened();
        if (target.Verification.OtherKeyTypes.Count > 0)
        {
            throw new InvalidOperationException($"{target.Path}: a non-age key holder ({string.Join(", ", target.Verification.OtherKeyTypes)}) holds a key, which rotate cannot remove; run 'recipients update {target.Path}' first.");
        }

        await ReportChanges(output, target, ct).ConfigureAwait(false);
        await EscapedOutput.Line(output, $"{target.Path}: a new data key for the {target.Rule.Recipients.Count} recipients of its rule; every value is encrypted again.", ct).ConfigureAwait(false);
        if (!settings.Force)
        {
            await EscapedOutput.Line(output, "Preview: nothing was written. Run again with --force to rotate.", ct).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        var identity = Identity(settings.IdentityPath);
        var rotated = await programs.Sops().Rotate(target.Bytes, target.Format, identity, target.Rule.Recipients, ct).ConfigureAwait(false);
        await target.Replace(rotated.IsSuccess ? rotated.Value : throw Failed(rotated.ErrorDetails?.Detail), ct).ConfigureAwait(false);
        await EscapedOutput.Line(output, $"{target.Path}: rotated.", ct).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    /// <summary>Lets a person edit the decrypted document in a private memory-backed directory.</summary>
    /// <exception cref="InvalidOperationException">The request is invalid or refused, or sops failed.</exception>
    public static async Task<int> Edit(string root, SecretsPrograms programs, EditSettings settings, TextWriter output, CancellationToken ct)
    {
        var target = await RewriteTarget.Read(root, programs, settings.File, ct).ConfigureAwait(false);
        target.RefuseWeakened();
        if (!target.Verification.IsExact)
        {
            throw new InvalidOperationException($"{target.Path}: its recipients are not exactly its rule's; run 'recipients update {target.Path}' first.");
        }

        var identity = Identity(settings.IdentityPath);
        var editor = EditorCommand.Create(settings.Editor, programs.ExecutableResolver);
        if (editor.IsSuccess && settings.EditorArguments.Count > 0)
        {
            editor = editor.Value.Append(settings.EditorArguments);
        }

        if (editor.IsFailure)
        {
            throw new InvalidOperationException(editor.ErrorDetails?.Detail ?? "The editor command is invalid.");
        }

        var sops = programs.Sops();
        var directory = MemoryBackedDirectory.Create(settings.TemporaryRoot);
        Result<string> edited;
        try
        {
            var session = new SopsEditSession
            {
                Editor = editor.Value,
                PrivateDirectory = directory,
                TerminalEnvironment = TerminalEnvironment(settings.TerminalEnvironment),
            };
            edited = await sops.Edit(target.Bytes, target.Format, identity, session, ct).ConfigureAwait(false);
        }
        catch
        {
            MemoryBackedDirectory.Remove(directory);
            throw;
        }

        // WHY: a directory that cannot be removed must not discard an edit sops completed, nor hide why sops failed.
        string? leftover = null;
        try
        {
            MemoryBackedDirectory.Remove(directory);
        }
        catch (InvalidOperationException exception)
        {
            leftover = exception.Message;
        }

        if (edited.IsFailure)
        {
            throw Failed(leftover is null ? edited.ErrorDetails?.Detail : $"{edited.ErrorDetails?.Detail} {leftover}");
        }

        var document = edited.Value;
        if (leftover is not null)
        {
            await target.Replace(document, ct).ConfigureAwait(false);
            throw new InvalidOperationException($"{target.Path}: saved, but {leftover}");
        }

        if (Encoding.UTF8.GetBytes(document).AsSpan().SequenceEqual(target.Bytes))
        {
            await EscapedOutput.Line(output, $"{target.Path}: unchanged.", ct).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        await target.Replace(document, ct).ConfigureAwait(false);
        await EscapedOutput.Line(output, $"{target.Path}: saved.", ct).ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private static AgeIdentityRef Identity(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            throw new InvalidOperationException("An identity file that can decrypt the data key is required.");
        }

        var identity = AgeIdentityRef.Create(path);
        return identity.IsSuccess ? identity.Value : throw new InvalidOperationException(identity.ErrorDetails?.Detail ?? "The identity file path is invalid.");
    }

    private static InvalidOperationException Failed(string? detail) => new($"{detail ?? "sops failed."} Nothing was written.");

    private static Dictionary<string, string> TerminalEnvironment(IReadOnlyDictionary<string, string> host)
    {
        Dictionary<string, string> kept = new(StringComparer.Ordinal);
        foreach (var name in EditSettings.TerminalVariableNames)
        {
            if (host.TryGetValue(name, out var value) && value.Length > 0)
            {
                kept[name] = name == "PATH"
                    ? string.Join(Path.PathSeparator, value.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(Path.IsPathFullyQualified))
                    : value;
            }
        }

        return kept;
    }

    private static async Task ReportChanges(TextWriter output, RewriteTarget target, CancellationToken ct)
    {
        foreach (var missing in target.Verification.Missing)
        {
            await EscapedOutput.Line(output, $"{target.Path}: add recipient {missing}", ct).ConfigureAwait(false);
        }

        foreach (var unexpected in target.Verification.Unexpected)
        {
            await EscapedOutput.Line(output, $"{target.Path}: remove recipient {unexpected}", ct).ConfigureAwait(false);
        }

        foreach (var other in target.Verification.OtherKeyTypes)
        {
            await EscapedOutput.Line(output, $"{target.Path}: remove non-age key holder {other}", ct).ConfigureAwait(false);
        }
    }
}
