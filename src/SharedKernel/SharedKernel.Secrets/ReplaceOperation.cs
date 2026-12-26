using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Encrypts new content into a file unless a receipt proves that the file already holds it. Nothing is decrypted, so no identity is needed.</summary>
internal static partial class ReplaceOperation
{
    private const string OtherAudience = "The rules of the files that must have the same recipients differ.";

    /// <summary>Runs the operation.</summary>
    public static async Task<Result<ReplaceOutcome>> Run(string root, SecretsPrograms programs, ReplaceSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            return Result.Ok(await Replace(root, programs, settings, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return Result.Error<ReplaceOutcome>(exception.Message);
        }
    }

    private static async Task<ReplaceOutcome> Replace(string root, SecretsPrograms programs, ReplaceSettings settings, CancellationToken cancellationToken)
    {
        var file = Valid(EncryptedFilePath.Create(settings.File));
        var format = file.Format ?? throw new InvalidOperationException("Only YAML and JSON files can be encrypted.");
        var target = Valid(file.ResolveUnder(root));
        var receipt = ReplaceReceipt.Create(root, settings);
        Refuse(UnencryptedNames.Problem(format, settings.Plaintext.Span));
        var rule = await Audience(root, settings, file, cancellationToken).ConfigureAwait(false);
        var existing = Path.Exists(target) ? await Read(root, settings, file, cancellationToken).ConfigureAwait(false) : null;
        if (existing is not null && await receipt.IsRecorded(existing.Ciphertext, cancellationToken).ConfigureAwait(false))
        {
            return ReplaceOutcome.Unchanged;
        }

        if (!settings.Apply)
        {
            return ReplaceOutcome.Pending;
        }

        var document = await Encrypt(programs.Sops(), format, rule, settings, cancellationToken).ConfigureAwait(false);
        var ciphertext = Encoding.UTF8.GetBytes(document);
        if (ciphertext.Length > VerifiedSopsDocument.MaxBytes)
        {
            throw new InvalidOperationException("The encrypted content is larger than 16 MiB.");
        }

        // WHY: Encryption takes time, and the rules can change meanwhile. The new file must match the rules that count when it is written.
        var current = await Audience(root, settings, file, cancellationToken).ConfigureAwait(false);
        if (RecipientLabels.Problem(ciphertext, format, current) is not null)
        {
            throw new InvalidOperationException("The encrypted content does not carry exactly the recipients of its creation rule; nothing was written.");
        }

        if (existing is not null)
        {
            await EncryptedFileReplacement.Replace(target, existing.Ciphertext.ToArray(), document, programs.FileReadTimeout, cancellationToken).ConfigureAwait(false);
        }
        else if (!NewEncryptedFile.TryCreate(root, file, ciphertext, cancellationToken))
        {
            throw new InvalidOperationException("The file was created while the operation ran; nothing was written. Run it again.");
        }

        await receipt.Record(ciphertext, cancellationToken).ConfigureAwait(false);
        return ReplaceOutcome.Replaced;
    }

    private static async Task<string> Encrypt(ISopsTool sops, SopsFormat format, SopsCreationRule rule, ReplaceSettings settings, CancellationToken cancellationToken)
    {
        var document = await sops.Encrypt(format, rule.Recipients, settings.Plaintext, cancellationToken).ConfigureAwait(false);
        if (document.IsFailure)
        {
            // WHY: A parse error of sops can quote its input, so only the exit code is reported.
            var exitCode = ExitCode().Match(document.ErrorDetails.Detail).Groups["code"].Value;
            throw new InvalidOperationException($"sops could not encrypt the content{(exitCode.Length > 0 ? $" (exit code {exitCode})" : string.Empty)}; nothing was written.");
        }

        Refuse(UnencryptedNames.EncryptedProblem(format, document.Value));
        return document.Value;
    }

    private static void Refuse(string? problem)
    {
        if (problem is not null)
        {
            throw new InvalidOperationException(problem);
        }
    }

    [GeneratedRegex("^sops exited with code (?<code>-?[0-9]{1,10}):", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ExitCode();

    private static T Valid<T>(Result<T> result)
        where T : notnull =>
        result.IsSuccess ? result.Value : throw new InvalidOperationException(result.ErrorDetails.Detail);

    /// <summary>Returns the rule of the file after the related files proved to have the same recipients.</summary>
    private static async Task<SopsCreationRule> Audience(string root, ReplaceSettings settings, EncryptedFilePath file, CancellationToken cancellationToken)
    {
        var rules = await SecretsConfigurationFile.Read(settings.RulesRoot ?? root, cancellationToken).ConfigureAwait(false);
        var rule = rules.FirstMatch(file) ?? throw new InvalidOperationException("No creation rule matches this file.");
        if (settings.ExactRecipients is { } count && rule.Recipients.Count != count)
        {
            throw new InvalidOperationException("The creation rule of the file does not have the required number of recipients.");
        }

        foreach (var related in settings.SameAudienceFiles.Select(static path => Valid(EncryptedFilePath.Create(path))))
        {
            if (rules.FirstMatch(related)?.Recipients.Equals(rule.Recipients) != true)
            {
                throw new InvalidOperationException(OtherAudience);
            }

            if (Path.Exists(Valid(related.ResolveUnder(root))))
            {
                _ = Valid(await VerifiedSopsDocument.Read(root, related, rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false));
            }
        }

        return rule;
    }

    /// <summary>Reads the file that will be replaced. One with other recipients is refused: a person decides about recipients, not a capture.</summary>
    private static async Task<VerifiedSopsDocument> Read(string root, ReplaceSettings settings, EncryptedFilePath file, CancellationToken cancellationToken)
    {
        var rules = await SecretsConfigurationFile.Read(settings.RulesRoot ?? root, cancellationToken).ConfigureAwait(false);
        var document = await VerifiedSopsDocument.Read(root, file, rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false);
        return document.IsSuccess
            ? document.Value
            : throw new InvalidOperationException(document.ErrorDetails.Detail + " The file is not replaced; correct its recipients first.");
    }
}
