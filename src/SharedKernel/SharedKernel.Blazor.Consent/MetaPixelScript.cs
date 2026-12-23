using System.Text;

namespace SharedKernel.Blazor.Consent;

/// <summary>Builds the inline script of the Meta Pixel from validated settings only.</summary>
internal static class MetaPixelScript
{
    /// <summary>The address of the script.</summary>
    public const string LoaderAddress = "https://connect.facebook.net/en_US/fbevents.js";

    private const string Queue = "!function(f){if(f.fbq)return;var n=f.fbq=function(){n.callMethod?n.callMethod.apply(n,arguments):n.queue.push(arguments)};if(!f._fbq)f._fbq=n;n.push=n;n.loaded=!0;n.version='2.0';n.queue=[]}(window);";

    /// <summary>Builds the inline script.</summary>
    /// <param name="pixelId">The validated pixel id.</param>
    /// <param name="granted">Whether Marketing consent is granted.</param>
    /// <param name="eventId">The validated event id, or <see langword="null" />.</param>
    /// <returns>The script text.</returns>
    public static string Build(string pixelId, bool granted, string? eventId)
    {
        var script = new StringBuilder(Queue);
        script.Append("fbq('consent','revoke');fbq('init','").Append(pixelId).Append("');");
        if (granted)
        {
            script.Append("fbq('consent','grant');");
            script.Append(eventId is null
                ? "fbq('track','PageView');"
                : "fbq('track','PageView',{},{eventID:'" + eventId + "'});");
        }

        return script.ToString();
    }
}
