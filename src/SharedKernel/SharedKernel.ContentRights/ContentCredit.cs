using SharedKernel.BuildingBlocks;
using SharedKernel.InputNormalization;
using SharedKernel.Results;

namespace SharedKernel.ContentRights;

/// <summary>The reviewed public credit of one content item, such as a photo, and its publication state.</summary>
/// <remarks>
/// A content item has at most one credit, which applies wherever the content item appears. Only the reviewed fields in
/// <see cref="ContentCreditFields"/> are kept here, and only a <see cref="ContentCreditStatus.Published"/> credit reaches
/// public output.
/// </remarks>
public sealed class ContentCredit
{
    /// <summary>The longest accepted creator name, work title or other free text of a credit.</summary>
    public const int MaxTextLength = 256;

    /// <summary>The longest accepted address of a credit.</summary>
    public const int MaxUrlLength = 2048;

    private ContentCredit(Guid subjectId, ContentCreditFields fields)
    {
        SubjectId = subjectId;
        CreatorName = fields.CreatorName;
        Apply(fields);
    }

    /// <summary>Required by object-relational mappers; do not call.</summary>
    private ContentCredit()
    {
        CreatorName = string.Empty;
    }

    /// <summary>Gets the credited content item.</summary>
    public Guid SubjectId
    {
        get; private set;
    }

    /// <summary>Gets the version of the credit. It starts at 1, and every stored change of the fields or the review state raises it.</summary>
    /// <remarks>The save raises it, so a method of the credit never does.</remarks>
    public long Version { get; private set; } = 1;

    /// <summary>Gets the public credit name of the content item's creator.</summary>
    public string CreatorName
    {
        get; private set;
    }

    /// <summary>Gets whether the creator is a person or an organization, when known.</summary>
    public ContentCreditEntityKind CreatorKind
    {
        get; private set;
    }

    /// <summary>Gets the original title of the work, kept apart from the localized label of the content item.</summary>
    public string? WorkTitle
    {
        get; private set;
    }

    /// <summary>Gets the public address of the original work.</summary>
    public WebUrl? SourceUrl
    {
        get; private set;
    }

    /// <summary>Gets the reviewed rights declaration.</summary>
    public ContentLicenseKind License
    {
        get; private set;
    }

    /// <summary>Gets the address of the declared terms.</summary>
    public WebUrl? LicenseTermsUrl
    {
        get; private set;
    }

    /// <summary>Gets the review state.</summary>
    public ContentCreditStatus Status
    {
        get; private set;
    }

    /// <summary>Gets a value indicating whether the credit appears in public output.</summary>
    public bool IsPublished => Status == ContentCreditStatus.Published;

    /// <summary>Gets the recorded fields.</summary>
    public ContentCreditFields Fields => new(CreatorName, CreatorKind, WorkTitle, SourceUrl, License, LicenseTermsUrl);

    /// <summary>Records a credit for a content item. The credit stays private until it is approved and published.</summary>
    /// <param name="subjectId">The credited content item.</param>
    /// <param name="fields">The reviewed credit fields.</param>
    /// <returns>The recorded credit, or field validation errors.</returns>
    /// <exception cref="ArgumentException"><paramref name="subjectId"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="fields"/> is <see langword="null"/>.</exception>
    public static Result<ContentCredit> Record(Guid subjectId, ContentCreditFields fields)
    {
        if (subjectId == Guid.Empty)
        {
            throw new ArgumentException("A content credit requires a content item identifier.", nameof(subjectId));
        }

        ArgumentNullException.ThrowIfNull(fields);

        var sanitized = Sanitize(fields);
        var errors = Validate(sanitized);
        return errors.Count > 0 ? ContentCreditErrors.Invalid(errors) : Result.Ok(new ContentCredit(subjectId, sanitized));
    }

    /// <summary>Replaces the recorded fields. A revised credit leaves public output until it is approved and published again.</summary>
    /// <param name="fields">The reviewed credit fields.</param>
    /// <returns>A success, or field validation errors that leave the credit unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fields"/> is <see langword="null"/>.</exception>
    public Result Revise(ContentCreditFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        var sanitized = Sanitize(fields);
        var errors = Validate(sanitized);
        if (errors.Count > 0)
        {
            return Result.Invalid("Content credit is invalid.", errors);
        }

        Apply(sanitized);
        return Result.Ok();
    }

    /// <summary>Approves the recorded fields for publication.</summary>
    /// <returns>A success, or a conflict when the credit is not awaiting approval.</returns>
    public Result Approve()
    {
        if (Status != ContentCreditStatus.Recorded)
        {
            return ContentCreditErrors.NotAwaitingApproval();
        }

        Status = ContentCreditStatus.Approved;
        return Result.Ok();
    }

    /// <summary>Publishes the approved fields with the content item.</summary>
    /// <returns>A success, or a conflict when the credit is not approved.</returns>
    public Result Publish()
    {
        if (Status != ContentCreditStatus.Approved)
        {
            return ContentCreditErrors.NotApproved();
        }

        Status = ContentCreditStatus.Published;
        return Result.Ok();
    }

    /// <summary>Withdraws the credit, removing it from public output at once. The credited item itself stays published.</summary>
    /// <returns>A success, or a conflict when the credit is already withdrawn.</returns>
    public Result Withdraw()
    {
        if (Status == ContentCreditStatus.Withdrawn)
        {
            return ContentCreditErrors.AlreadyWithdrawn();
        }

        Status = ContentCreditStatus.Withdrawn;
        return Result.Ok();
    }

    /// <summary>Gets the public credit for display and image metadata, only while the credit is published.</summary>
    /// <returns>The approved public fields, or <see langword="null"/> when the credit is not published.</returns>
    public PublicContentCredit? GetPublicCredit() => IsPublished && CreateAttribution(Fields).TryGetValue(out var attribution)
        ? attribution.ToPublicCredit()
        : null;

    private void Apply(ContentCreditFields fields)
    {
        CreatorName = fields.CreatorName;
        CreatorKind = fields.CreatorKind;
        WorkTitle = fields.WorkTitle;
        SourceUrl = fields.SourceUrl;
        License = fields.License;
        LicenseTermsUrl = fields.LicenseTermsUrl;
        Status = ContentCreditStatus.Recorded;
    }

    private static ContentCreditFields Sanitize(ContentCreditFields fields) => fields with
    {
        CreatorName = StringSanitizer.Sanitize(fields.CreatorName) ?? string.Empty,
        WorkTitle = Optional(fields.WorkTitle),
    };

    private static string? Optional(string? value) => StringSanitizer.Sanitize(value) is { Length: > 0 } sanitized ? sanitized : null;

    private static Dictionary<string, string[]> Validate(ContentCreditFields fields)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(fields.CreatorName))
        {
            errors[nameof(ContentCreditFields.CreatorName)] = ["The credit name is required."];
        }

        MaxLength(errors, nameof(ContentCreditFields.CreatorName), fields.CreatorName, MaxTextLength);
        MaxLength(errors, nameof(ContentCreditFields.WorkTitle), fields.WorkTitle, MaxTextLength);
        MaxLength(errors, nameof(ContentCreditFields.SourceUrl), fields.SourceUrl?.Value, MaxUrlLength);
        MaxLength(errors, nameof(ContentCreditFields.LicenseTermsUrl), fields.LicenseTermsUrl?.Value, MaxUrlLength);
        if (!Enum.IsDefined(fields.CreatorKind))
        {
            errors[nameof(ContentCreditFields.CreatorKind)] = ["The creator kind is not defined."];
        }

        if (errors.Count == 0 && CreateAttribution(fields).ErrorDetails?.ValidationErrors is { } rightsErrors)
        {
            foreach (var (field, messages) in rightsErrors)
            {
                errors[FieldName(field)] = [.. messages];
            }
        }

        return errors;
    }

    private static void MaxLength(Dictionary<string, string[]> errors, string field, string? value, int maxLength)
    {
        if (value?.Length > maxLength)
        {
            errors[field] = [$"{field} cannot exceed {maxLength} characters."];
        }
    }

    private static Result<ContentAttribution> CreateAttribution(ContentCreditFields fields)
    {
        var license = ContentLicense.Create(fields.License, termsUrl: fields.LicenseTermsUrl?.Value);
        if (license.IsFailure)
        {
            return license.ConvertError<ContentLicense, ContentAttribution>();
        }

        return ContentAttribution.Create(new ContentAttributionDefinition
        {
            Title = fields.WorkTitle,
            Parties = [new ContentCreditParty(fields.CreatorName, ContentCreditRole.Creator, fields.CreatorKind)],
            OriginalSourceUrl = fields.SourceUrl?.Value,
            License = license.Value,
        });
    }

    /// <summary>Maps a rights field to the reviewed field; sanitized text already satisfies the one-line text rules.</summary>
    private static string FieldName(string rightsField) => rightsField switch
    {
        "originalSourceUrl" => nameof(ContentCreditFields.SourceUrl),
        "termsUrl" => nameof(ContentCreditFields.LicenseTermsUrl),
        _ => nameof(ContentCreditFields.License),
    };
}
