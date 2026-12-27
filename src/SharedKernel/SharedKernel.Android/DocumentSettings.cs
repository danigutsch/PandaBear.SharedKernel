using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>Validates the settings that name encrypted documents.</summary>
internal static class DocumentSettings
{
    private const int MaxRecipients = 64;

    /// <summary>Returns the problem of an optional document, or <see langword="null"/>.</summary>
    public static string? Problem(string? document, string name) =>
        document is null || RepositoryPath.IsValid(document) ? null : $"{name} must be a relative path with '/' separators.";

    /// <summary>Returns the problem of the settings that describe who may read a document, or <see langword="null"/>.</summary>
    public static string? AudienceProblem(int? exactRecipients, IReadOnlyList<string>? sameAudienceDocuments) => true switch
    {
        _ when exactRecipients is < 1 or > MaxRecipients => "exactRecipients must be from 1 to 64.",
        _ when sameAudienceDocuments?.Any(static document => !RepositoryPath.IsValid(document)) == true => "sameAudienceDocuments must hold relative paths with '/' separators.",
        _ => null,
    };
}
