using Microsoft.AspNetCore.Http.HttpResults;
using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>Builds the response bodies of the Branding endpoints from the settings and the validation errors.</summary>
internal static class BrandingResponses
{
    /// <summary>Builds the validation problem for settings that name a logo other than the stored one.</summary>
    internal static ProblemHttpResult ForeignLogoProblem() =>
        TypedResults.Problem(TypedResults.ValidationProblem(
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [nameof(BrandingSettingsDto.LogoUri)] =
                    ["The logo can only be replaced by uploading an image, or removed by leaving the logo URI empty."]
            },
            detail: "Branding settings are invalid.").ProblemDetails);

    /// <summary>Maps a snapshot to the management response with its source epoch and revision.</summary>
    internal static BrandingManagementSettingsDto ToManagementDto(BrandingSettingsSnapshot snapshot) => new()
    {
        BrandName = snapshot.Settings.BrandName,
        PrimaryColor = snapshot.Settings.PrimaryColor,
        AccentColor = snapshot.Settings.AccentColor,
        BackgroundColor = snapshot.Settings.BackgroundColor,
        TextColor = snapshot.Settings.TextColor,
        HeadingFontFamily = snapshot.Settings.HeadingFontFamily,
        BodyFontFamily = snapshot.Settings.BodyFontFamily,
        LogoUri = snapshot.Settings.LogoUri is null ? null : new Uri(snapshot.Settings.LogoUri, UriKind.RelativeOrAbsolute),
        SourceEpoch = snapshot.SourceEpoch,
        SourceRevision = snapshot.SourceRevision
    };

    /// <summary>Maps settings to the public response.</summary>
    internal static BrandingSettingsDto ToDto(BrandingSettings settings)
    {
        return new BrandingSettingsDto
        {
            BrandName = settings.BrandName,
            PrimaryColor = settings.PrimaryColor,
            AccentColor = settings.AccentColor,
            BackgroundColor = settings.BackgroundColor,
            TextColor = settings.TextColor,
            HeadingFontFamily = settings.HeadingFontFamily,
            BodyFontFamily = settings.BodyFontFamily,
            LogoUri = settings.LogoUri
        };
    }

    /// <summary>ProblemHttpResult avoids adding a new published 400 response while preserving the validation payload.</summary>
    internal static ProblemHttpResult ToValidationProblem(ResultError error)
    {
        var validationProblem = TypedResults.ValidationProblem(ToValidationProblemDictionary(error.ValidationErrors), detail: error.Detail);
        return TypedResults.Problem(validationProblem.ProblemDetails);
    }

    private static Dictionary<string, string[]> ToValidationProblemDictionary(IReadOnlyDictionary<string, IReadOnlyList<string>>? validationErrors)
    {
        if (validationErrors is null)
        {
            return [];
        }

        var result = new Dictionary<string, string[]>(validationErrors.Count, StringComparer.Ordinal);
        foreach (var (field, messages) in validationErrors)
        {
            result[field] = [.. messages];
        }

        return result;
    }
}
