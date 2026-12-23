using System.Globalization;

namespace PrivacyConsent.Sample;

/// <summary>The privacy notice of the operator in the sample settings, with the form that withdraws consent on the same page, in the language of the request.</summary>
public sealed partial class PrivacyNoticePage
{
    private static string Title => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "Aviso de privacidade" : "Privacy notice";
}
