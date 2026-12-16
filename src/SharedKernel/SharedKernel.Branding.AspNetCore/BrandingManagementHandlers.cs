using Microsoft.AspNetCore.Http.HttpResults;
using SharedKernel.HttpCaching.AspNetCore;
using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore;

/// <summary>Handles the management Branding routes: reading, saving, replacing the logo and removing it, each behind an entity-tag precondition.</summary>
internal static class BrandingManagementHandlers
{
    /// <summary>Returns the current settings with their entity tag, or a 503 problem before the first revision.</summary>
    internal static async Task<IResult> GetManagementSettings(
        IBrandingSettingsRevisionStore store,
        BrandingTelemetry telemetry,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var current = await store.GetCurrent(ct).ConfigureAwait(false);
        if (current is null)
        {
            return TypedResults.Problem(
                "Branding revisions have not started yet.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        telemetry.ObserveRevision(current.SourceRevision);
        httpContext.Response.Headers.ETag = BrandingEntityTags.Format(current.SourceEpoch, current.SourceRevision);
        return TypedResults.Ok(BrandingResponses.ToManagementDto(current));
    }

    /// <summary>Saves new settings when the entity tag matches the current revision and the logo is kept or cleared.</summary>
    internal static async Task<Results<Ok<BrandingManagementSettingsDto>, ProblemHttpResult>> SaveSettings(
        BrandingSettingsDto request,
        BrandingEndpointOptions options,
        IBrandingSettingsRevisionStore store,
        BrandingTelemetry telemetry,
        BrandingPublicCache publicCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!IfMatchCondition.TryRead(httpContext.Request, out var ifMatch, out var problem))
        {
            return problem;
        }

        var settings = BrandingSettings.Create(request, options.AllowedFontFamilies);
        if (settings.IsFailure)
        {
            return BrandingResponses.ToValidationProblem(settings.ErrorDetails);
        }

        var additional = options.AdditionalValidation(request);
        if (additional.IsFailure)
        {
            return BrandingResponses.ToValidationProblem(additional.ErrorDetails!);
        }

        var foreignLogo = false;
        BrandingSettingsSnapshot? saved;
        try
        {
            saved = await store.SaveIfMatch(
                settings.Value,
                current =>
                {
                    foreignLogo = !KeepsOrClearsLogo(current, settings.Value);
                    return !foreignLogo && Matches(ifMatch, current);
                },
                ct).ConfigureAwait(false);
        }
        catch (BrandingRevisionConflictException)
        {
            saved = null;
        }

        if (foreignLogo)
        {
            return BrandingResponses.ForeignLogoProblem();
        }

        if (saved is null)
        {
            return PreconditionProblems.Failed();
        }

        telemetry.ObserveRevision(saved.SourceRevision);
        await publicCache.Invalidate().ConfigureAwait(false);
        return TypedResults.Ok(BrandingResponses.ToManagementDto(saved));
    }

    /// <summary>Takes an uploaded logo through the intake and stores it when the entity tag matches.</summary>
    internal static async Task<Results<Ok<BrandingManagementSettingsDto>, ProblemHttpResult>> UploadLogo(
        IBrandingLogoIntake intake,
        IBrandingSettingsRevisionStore store,
        BrandingTelemetry telemetry,
        BrandingPublicCache publicCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!IfMatchCondition.TryRead(httpContext.Request, out var ifMatch, out var problem))
        {
            return problem;
        }

        if (await HasStaleSnapshot(store, ifMatch, ct).ConfigureAwait(false))
        {
            return PreconditionProblems.Failed();
        }

        var logo = await intake.Process(httpContext.Request.Body, httpContext.Request.ContentType, ct).ConfigureAwait(false);
        if (logo.IsFailure)
        {
            return logo.Status is ResultStatus.Invalid
                ? BrandingResponses.ToValidationProblem(logo.ErrorDetails)
                : TypedResults.Problem(logo.ErrorDetails.Detail, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return await ReplaceLogo(logo.Value, ifMatch, store, telemetry, publicCache, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Cheap fail-fast read so a stale tag skips the scan and re-encode. The store re-checks the precondition when it writes,
    /// and a missing snapshot is left to the store to report.
    /// </summary>
    private static async Task<bool> HasStaleSnapshot(IBrandingSettingsRevisionStore store, IfMatchCondition ifMatch, CancellationToken ct) =>
        await store.GetCurrent(ct).ConfigureAwait(false) is { } current && !Matches(ifMatch, current);

    /// <summary>Removes the logo when the entity tag matches.</summary>
    internal static async Task<Results<Ok<BrandingManagementSettingsDto>, ProblemHttpResult>> RemoveLogo(
        IBrandingSettingsRevisionStore store,
        BrandingTelemetry telemetry,
        BrandingPublicCache publicCache,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!IfMatchCondition.TryRead(httpContext.Request, out var ifMatch, out var problem))
        {
            return problem;
        }

        return await ReplaceLogo(null, ifMatch, store, telemetry, publicCache, ct).ConfigureAwait(false);
    }

    private static async Task<Results<Ok<BrandingManagementSettingsDto>, ProblemHttpResult>> ReplaceLogo(
        BrandingLogo? logo,
        IfMatchCondition ifMatch,
        IBrandingSettingsRevisionStore store,
        BrandingTelemetry telemetry,
        BrandingPublicCache publicCache,
        CancellationToken ct)
    {
        var unavailable = false;
        BrandingSettingsSnapshot? saved;
        try
        {
            saved = await store.ReplaceLogoIfMatch(
                logo,
                current =>
                {
                    unavailable = current is null;
                    return !unavailable && Matches(ifMatch, current);
                },
                ct).ConfigureAwait(false);
        }
        catch (BrandingRevisionConflictException)
        {
            saved = null;
        }

        if (unavailable)
        {
            return TypedResults.Problem(
                "Branding revisions have not started yet.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (saved is null)
        {
            return PreconditionProblems.Failed();
        }

        telemetry.ObserveRevision(saved.SourceRevision);
        await publicCache.Invalidate().ConfigureAwait(false);
        return TypedResults.Ok(BrandingResponses.ToManagementDto(saved));
    }

    private static bool Matches(IfMatchCondition ifMatch, BrandingSettingsSnapshot? current) =>
        current is not null && ifMatch.Matches(BrandingEntityTags.Format(current.SourceEpoch, current.SourceRevision));

    private static bool KeepsOrClearsLogo(BrandingSettingsSnapshot? current, BrandingSettings requested) =>
        requested.LogoUri is null || (current is not null && string.Equals(requested.LogoUri, current.Settings.LogoUri, StringComparison.Ordinal));
}
