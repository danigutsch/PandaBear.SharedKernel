using System.Globalization;
using System.Net;
using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Verifies one fixed monitoring operation without echoing remote bodies or credentials.</summary>
/// <param name="Name">The stable operation name used in the operator report.</param>
/// <param name="Address">The site-selected address for this operation.</param>
/// <param name="Expected">The HTTP status the selected endpoint must return.</param>
/// <param name="Expectation">The application evidence associated with the operation.</param>
internal sealed record MonitoringCheck(string Name, Uri Address, HttpStatusCode Expected, MonitoringExpectation Expectation)
{
    /// <summary>Builds the ordered operations for the primary and standby applications.</summary>
    internal static MonitoringCheck[] For(MonitoringPair pair) =>
    [
        new("primary-browser", pair.StatusIngress, HttpStatusCode.Found, MonitoringExpectation.AuthorizationRedirect),
        new("primary-notifications", new Uri(pair.Notifications, "v1/health"), HttpStatusCode.OK, MonitoringExpectation.HealthyNotification),
        new("primary-direct-health", new Uri(pair.DirectStatus, "health"), HttpStatusCode.OK, MonitoringExpectation.DirectHealth),
        new("primary-direct-statuses", new Uri(pair.DirectStatus, "api/v1/endpoints/statuses"), HttpStatusCode.Unauthorized, MonitoringExpectation.ProtectedStatuses),
        new("primary-topic", new Uri(pair.Notifications, pair.Topic), HttpStatusCode.Forbidden, MonitoringExpectation.DeniedPublication),
        new("standby-health", new Uri(pair.StandbyStatus, "health"), HttpStatusCode.OK, MonitoringExpectation.HealthyStandby),
        new("standby-browser", pair.StandbyStatus, HttpStatusCode.Unauthorized, MonitoringExpectation.ProtectedStandby),
        new("standby-notifications", new Uri(pair.StandbyNotifications, "v1/health"), HttpStatusCode.OK, MonitoringExpectation.HealthyNotification),
        new("standby-topic", new Uri(pair.StandbyNotifications, pair.Topic), HttpStatusCode.Forbidden, MonitoringExpectation.DeniedPublication)
    ];

    /// <summary>Sends the operation and judges the answer; the message names the operation and its address and is redacted.</summary>
    internal async Task<SmokeVerdict> Verify(HttpClient client, MonitoringPair pair, TimeSpan timeout, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        try
        {
            using var response = await MonitoringRequest.Send(client, this, deadline.Token).ConfigureAwait(false);
            if (response.StatusCode != Expected)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"expected HTTP {(int)Expected}, received {(int)response.StatusCode}"));
            }

            var difference = Expectation switch
            {
                MonitoringExpectation.AuthorizationRedirect => VerifyAuthorization(pair.AuthorizationEndpoint, response.Headers.Location),
                MonitoringExpectation.HealthyNotification => await CheckJson(response.Content, "healthy", JsonValueKind.True, deadline.Token).ConfigureAwait(false),
                MonitoringExpectation.HealthyStandby => await CheckJson(response.Content, "status", JsonValueKind.String, deadline.Token).ConfigureAwait(false),
                MonitoringExpectation.ProtectedStandby => CheckHeaders(pair, response),
                _ => null
            };
            return difference is null ? SmokeVerdict.Pass($"{Name} {Address}") : Fail(difference);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return SmokeVerdict.Unproven($"{Name} {Address} request timed out");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException)
        {
            return SmokeVerdict.Unproven($"{Name} {Address} the application response could not be read");
        }
    }

    private SmokeVerdict Fail(string difference) => SmokeVerdict.Fail($"{Name} {Address} {difference}");

    private static string? VerifyAuthorization(Uri expected, Uri? location)
    {
        if (location is not { IsAbsoluteUri: true } || location.UserInfo.Length != 0 ||
            Uri.Compare(expected, location, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return "redirect did not reach the declared authorization endpoint";
        }

        var path = expected.AbsolutePath.TrimEnd('/');
        return location.AbsolutePath.Equals(expected.AbsolutePath, StringComparison.Ordinal) || location.AbsolutePath.StartsWith(path + "/", StringComparison.Ordinal)
            ? null : "redirect used a different authorization path";
    }

    private static async Task<string?> CheckJson(HttpContent content, string key, JsonValueKind kind, CancellationToken token)
    {
        var body = await BoundedReader.ReadContent(content, 64 * 1024, token).ConfigureAwait(false);
        if (body is null)
        {
            return "health response exceeds 64 KiB";
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(key, out var value) && value.ValueKind == kind &&
            (kind != JsonValueKind.String || value.GetString() == "UP") ? null : "unexpected application health value for " + key;
    }

    private static string? CheckHeaders(MonitoringPair pair, HttpResponseMessage response)
    {
        var found = response.Headers.Concat(response.Content.Headers).Select(static header => header.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = pair.RequiredErrorHeaders.Where(name => !found.Contains(name)).ToArray();
        var forbidden = pair.ForbiddenErrorHeaders.Where(found.Contains).ToArray();
        if (missing.Length == 0 && forbidden.Length == 0)
        {
            return null;
        }

        return "error-response headers: missing [" + string.Join(", ", missing) + "], present forbidden [" + string.Join(", ", forbidden) + "]";
    }
}
