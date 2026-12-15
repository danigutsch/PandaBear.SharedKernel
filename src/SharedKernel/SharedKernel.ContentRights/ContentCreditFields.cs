using SharedKernel.BuildingBlocks;

namespace SharedKernel.ContentRights;

/// <summary>The reviewed fields of a content credit, which are the only fields that public output may show.</summary>
/// <param name="CreatorName">The public credit name of the creator of the content item.</param>
/// <param name="CreatorKind">Whether the creator is a person or an organization, when the review established it.</param>
/// <param name="WorkTitle">The original title of the work as supplied by its source, kept apart from the localized label of the content item.</param>
/// <param name="SourceUrl">The public address of the original work.</param>
/// <param name="License">The rights declaration established by the review.</param>
/// <param name="LicenseTermsUrl">The address of the declared terms.</param>
public sealed record ContentCreditFields(
    string CreatorName,
    ContentCreditEntityKind CreatorKind,
    string? WorkTitle,
    WebUrl? SourceUrl,
    ContentLicenseKind License,
    WebUrl? LicenseTermsUrl);
