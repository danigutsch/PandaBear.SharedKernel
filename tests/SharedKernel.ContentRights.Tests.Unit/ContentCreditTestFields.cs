namespace SharedKernel.ContentRights.Tests.Unit;

/// <summary>Builds valid credit fields for the content credit tests.</summary>
internal static class ContentCreditTestFields
{
    /// <summary>Creates fields that pass validation: a person credited under a Creative Commons license.</summary>
    public static ContentCreditFields Valid() => new(
        "Ana Souza",
        ContentCreditEntityKind.Person,
        "Sunrise",
        WebUrl.Create("https://example.com/sunrise").ShouldBeSuccess(),
        ContentLicenseKind.CcBy,
        WebUrl.Create("https://creativecommons.org/licenses/by/4.0/").ShouldBeSuccess());
}
