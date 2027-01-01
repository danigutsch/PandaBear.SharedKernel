using SharedKernel.Results;
using SharedKernel.Terminal.Gui;

namespace SharedKernel.Secrets.Review;

/// <summary>Formats public metadata for terminal display without opening decrypted content.</summary>
internal static class SecretFileDetails
{
    /// <summary>Formats an inspection as a two-column field and value table.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Rows(Result<SecretFileMetadata> inspection)
    {
        if (inspection.IsFailure)
        {
            return [["Inspection", TerminalText.OneLine(inspection.ErrorDetails?.Detail ?? "The file could not be inspected.")]];
        }

        SecretFileMetadata metadata = inspection.Value;
        return metadata.Kind == SecretFileKind.Age ? AgeRows() : SopsRows(metadata);
    }

    private static IReadOnlyList<IReadOnlyList<string>> AgeRows() =>
        [["Format", "Standalone age"], ["Recipients", "Unavailable from a standalone age file"], ["Creation rule", "SOPS rules do not apply"], ["Content", TerminalText.Mask]];

    private static List<IReadOnlyList<string>> SopsRows(SecretFileMetadata metadata)
    {
        List<IReadOnlyList<string>> rows = [["Format", "SOPS"], ["Creation rule", TerminalText.OneLine(metadata.Rule?.PathRegex ?? "No matching rule")]];
        if (metadata.Rule is { } rule)
        {
            rows.AddRange(rule.Recipients.Recipients.Select(static recipient => (IReadOnlyList<string>)["Rule recipient", recipient.Value]));
        }

        if (metadata.Recipients is { } recipients)
        {
            rows.AddRange(recipients.Age.Select(static recipient => (IReadOnlyList<string>)["Reported recipient", recipient.Value]));
            rows.AddRange(recipients.OtherKeyTypes.Select(static key => (IReadOnlyList<string>)["Other key type", TerminalText.OneLine(key)]));
            rows.AddRange(recipients.Concerns.Select(static concern => (IReadOnlyList<string>)["Concern", TerminalText.OneLine(concern)]));
        }

        rows.Add(["Content", TerminalText.Mask]);
        return rows;
    }
}
