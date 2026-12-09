using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates monitoring origins, the notification topic and the response-header policy before requests are made.</summary>
internal static class MonitoringPairValidation
{
    /// <summary>Reports invalid origins, topics and response-header declarations for a pair.</summary>
    internal static void Validate(MonitoringPair pair, ValidationErrors errors)
    {
        var field = "monitoringPairs." + pair.Id;
        ValidateUri(pair.StatusIngress, field + ".statusIngress", errors);
        ValidateUri(pair.Notifications, field + ".notifications", errors);
        ValidateUri(pair.StandbyStatus, field + ".standbyStatus", errors);
        ValidateUri(pair.StandbyNotifications, field + ".standbyNotifications", errors);
        ValidateUri(pair.DirectStatus, field + ".directStatus", errors, allowHttp: true);
        ValidateUri(pair.AuthorizationEndpoint, field + ".authorizationEndpoint", errors, endpoint: true);
        if (pair.StatusIngress == pair.StandbyStatus || pair.Notifications == pair.StandbyNotifications)
        {
            errors.Add(field, "Primary and standby ingress origins must be distinct for each service.");
        }

        if (pair.Topic is not { Length: > 0 and <= 64 } || !pair.Topic.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            errors.Add(field + ".topic", "Choose a single notification topic containing only ASCII letters, digits, hyphens or underscores.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (pair.RequiredErrorHeaders.Count == 0 || !pair.RequiredErrorHeaders.Concat(pair.ForbiddenErrorHeaders).All(name => Header(name) && names.Add(name)))
        {
            errors.Add(field, "Declare at least one required error header and use distinct HTTP header names across both lists.");
        }
    }

    private static void ValidateUri(Uri value, string field, ValidationErrors errors, bool allowHttp = false, bool endpoint = false)
    {
        if (!value.IsAbsoluteUri || !(value.Scheme == Uri.UriSchemeHttps || allowHttp && value.Scheme == Uri.UriSchemeHttp) ||
            value.Host.Length == 0 || value.UserInfo.Length != 0 || value.Query.Length != 0 || value.Fragment.Length != 0 ||
            (endpoint ? value.AbsolutePath == "/" : value.AbsolutePath != "/"))
        {
            errors.Add(field, endpoint ? "Use a credential-free HTTPS authorization endpoint." : "Use a credential-free HTTP service origin with the required transport.");
        }
    }

    private static bool Header(string value) =>
        !string.IsNullOrEmpty(value) && value.All(static c => char.IsAsciiLetterOrDigit(c) || "!#$%&'*+-.^_`|~".Contains(c, StringComparison.Ordinal));
}
