namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>States what a test expects of a content license, in the caller's words.</summary>
internal static class ContentLicenseShouldExtensions
{
    /// <summary>Asserts that the license kept the declared wording and URL but resolved no standard tool.</summary>
    /// <param name="license">The license to inspect.</param>
    /// <param name="declaredTerms">The terms wording that was declared.</param>
    /// <param name="declaredTermsUrl">The terms URL that was declared, or <see langword="null"/>.</param>
    public static void ShouldBeUnresolved(this ContentLicense license, string declaredTerms, string? declaredTermsUrl)
    {
        ArgumentNullException.ThrowIfNull(license);
        license.Kind.ShouldBe(ContentLicenseKind.Unknown);
        license.DeclaredTerms.ShouldBe(declaredTerms);
        license.DeclaredTermsUrl.ShouldBe(declaredTermsUrl);
        license.CanonicalTermsUrl.ShouldBeNull();
    }
}
