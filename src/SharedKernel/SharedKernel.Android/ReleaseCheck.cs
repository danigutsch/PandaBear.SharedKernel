using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.Android;

/// <summary>
/// Checks that the releases Obtainium would install still match reviewed pins. A pin holds regular expressions for the tag, the title and the APK file
/// name, and a recorded release list with the tags that must and must not be selected. No APK is downloaded and no digest or signature is checked.
/// </summary>
public sealed class ReleaseCheck
{
    private const int MaxShownLength = 200;

    /// <summary>The largest policy: 16 MiB.</summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    private readonly ReleasePolicy _policy;
    private readonly bool _hasDetails;

    private ReleaseCheck(ReleasePolicy policy, bool hasDetails)
    {
        _policy = policy;
        _hasDetails = hasDetails;
    }

    /// <summary>Reads a policy.</summary>
    /// <param name="policy">JSON with <c>version</c> 1, <c>apps</c> as in an app declaration, and <c>pins</c> by app name. Each GitHub app needs a pin, unless its <c>overrideSource</c> selects another type, and each pin a GitHub app. The optional <c>acknowledgedUnsupported</c> names the apps whose source may stay unsupported.</param>
    /// <param name="settings">How far the check looks back.</param>
    /// <param name="hasDetails">Whether the report names the apps and their tags. Without it the report holds only positions and counts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The settings or the policy is invalid. The message names the position of an app and no value.</exception>
    public static ReleaseCheck Create(ReadOnlySpan<byte> policy, ReleaseSettings settings, bool hasDetails)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Problem is { } problem
            ? throw new InvalidOperationException("The release settings are invalid: " + problem)
            : new ReleaseCheck(ReleasePolicy.Parse(policy, settings), hasDetails);
    }

    /// <summary>Checks the recorded lists, and then the published releases when a client is given and no recorded list failed.</summary>
    /// <param name="client">
    /// The client for anonymous requests to <c>api.github.com</c> and <c>f-droid.org</c>, or <see langword="null"/> to use no network. Use a handler that
    /// follows no redirect and keeps no cookies. An answer from another address is a failure.
    /// </param>
    /// <param name="output">Receives the report. Names and tags are written as JSON text, so no control character of a release reaches it.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A recorded list is invalid, or an expression takes longer than 200 milliseconds for one name.</exception>
    public async Task<ReleaseCheckResult> Run(HttpClient? client, TextWriter output, CancellationToken cancellationToken) =>
        await Run(client, output, TimeProvider.System, cancellationToken).ConfigureAwait(false);

    /// <summary>Checks the releases like the other overload, with a clock for the limit of a request.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A recorded list is invalid.</exception>
    internal async Task<ReleaseCheckResult> Run(HttpClient? client, TextWriter output, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        var failures = 0;
        foreach (var source in _policy.Sources)
        {
            failures += await CheckRecorded(source, output, cancellationToken).ConfigureAwait(false) ? 0 : 1;
        }

        var pinned = _policy.Sources.Count(static source => source.Selection is not null);
        var unsupported = _policy.Sources.Count(static source => source.Endpoint is null);
        var unacknowledged = _policy.Sources.Count(static source => source.Endpoint is null && !source.IsAcknowledged);
        await Line(output, $"Recorded release lists: {pinned}, failures: {failures}. Unsupported sources, not proven: {unsupported}. Not acknowledged in the policy: {unacknowledged}.", cancellationToken).ConfigureAwait(false);
        if (client is null || failures > 0)
        {
            string[] notJudged = [.. _policy.Sources.Where(static source => source is { Endpoint: not null, Selection: null }).Select(Label)];
            var names = notJudged.Length == 0 ? string.Empty : $" ({string.Join(", ", notJudged)})";
            await Line(output, $"Published releases not proven: no network request was made. Sources that only the network can judge, not judged: {notJudged.Length}{names}.", cancellationToken).ConfigureAwait(false);
            return new ReleaseCheckResult(pinned, failures, verifiedCount: 0, unprovenCount: 0, unsupported, unacknowledged, usedNetwork: false) { NotJudgedCount = notJudged.Length };
        }

        var verified = 0;
        var unproven = 0;
        foreach (var source in _policy.Sources.Where(static source => source.Endpoint is not null))
        {
            var isVerified = await CheckPublished(client, source, output, time, cancellationToken).ConfigureAwait(false);
            verified += isVerified == true ? 1 : 0;
            failures += isVerified == false ? 1 : 0;
            unproven += isVerified is null ? 1 : 0;
        }

        await Line(output, $"Published releases verified: {verified}, failures: {failures}, not reachable and not proven: {unproven}.", cancellationToken).ConfigureAwait(false);
        return new ReleaseCheckResult(pinned, failures, verified, unproven, unsupported, unacknowledged, usedNetwork: true);
    }

    private static async Task Line(TextWriter output, FormattableString text, CancellationToken cancellationToken) =>
        await output.WriteLineAsync(text.ToString(CultureInfo.InvariantCulture).AsMemory(), cancellationToken).ConfigureAwait(false);

    private async Task<bool> CheckRecorded(ReleaseSource source, TextWriter output, CancellationToken cancellationToken)
    {
        var label = Label(source);
        if (source is not { Selection: { } selection, Recorded: { } recorded })
        {
            if (source.Problem is { } reason)
            {
                await Line(output, $"{label}: unsupported source, not proven: {reason}.", cancellationToken).ConfigureAwait(false);
            }
            else if (source.Endpoint is null && _hasDetails)
            {
                await Line(output, $"{label}: unsupported source, not proven.", cancellationToken).ConfigureAwait(false);
            }

            return true;
        }

        var found = Select(() => selection.CheckRecorded(recorded));
        if (found.Problem is { } problem)
        {
            await Line(output, $"{label}: the recorded list failed: {problem}.", cancellationToken).ConfigureAwait(false);
        }

        if (_hasDetails)
        {
            await Line(output, $"{label}: recorded list, {Describe(selection, found)}", cancellationToken).ConfigureAwait(false);
        }

        if (!selection.IsByDate)
        {
            await Line(output, $"{label}: every eligible release was checked, because the order that Obtainium installs in is not proven.", cancellationToken).ConfigureAwait(false);
        }

        return found.Problem is null;
    }

    /// <summary>Returns whether the published releases pass, or <see langword="null"/> when the source could not be reached.</summary>
    private async Task<bool?> CheckPublished(HttpClient client, ReleaseSource source, TextWriter output, TimeProvider time, CancellationToken cancellationToken)
    {
        var label = Label(source);
        var (body, status) = await ReleaseMetadata.Read(client, source.Endpoint!, time, cancellationToken).ConfigureAwait(false);
        var answer = status is { } code ? string.Create(CultureInfo.InvariantCulture, $"HTTP {code}") : "no answer";
        if (status is null or 403 or 429 or >= 500)
        {
            await Line(output, $"{label}: not reachable and not proven ({answer}).", cancellationToken).ConfigureAwait(false);
            return null;
        }

        var (isVerified, detail) = source.Selection is { } selection ? CheckReleases(selection, body) : CheckBuild(source.Package, body);
        if (_hasDetails && detail is not null)
        {
            await Line(output, $"{label}: published releases, {detail}", cancellationToken).ConfigureAwait(false);
        }

        if (!isVerified)
        {
            await Line(output, $"{label}: no valid metadata, no build, or a release outside its pin ({answer}).", cancellationToken).ConfigureAwait(false);
        }

        return isVerified;
    }

    private static (bool IsVerified, string? Detail) CheckReleases(ReleaseSelection selection, JsonNode? body)
    {
        if (body is not JsonArray releases)
        {
            return (false, null);
        }

        try
        {
            var found = Select(() => selection.CheckPublished(releases));
            return (found.Problem is null, Describe(selection, found) + (found.Problem is { } problem ? $" Problem: {problem}." : string.Empty));
        }
        catch (InvalidOperationException)
        {
            return (false, null);
        }
    }

    private static (bool IsVerified, string? Detail) CheckBuild(string? package, JsonNode? body) =>
        body is JsonObject app
        && StrictJson.Text(app, "packageName") == package
        && app["packages"] is JsonArray { Count: > 0 } builds
        && builds[0] is JsonObject build
        && build["versionCode"] is JsonValue code
        && code.TryGetValue<long>(out var version)
        && version > 0
            ? (true, string.Create(CultureInfo.InvariantCulture, $"F-Droid build with versionCode {version}."))
            : (false, null);

    private static ReleaseFinding Select(Func<ReleaseFinding> check)
    {
        try
        {
            return check();
        }
        catch (RegexMatchTimeoutException exception)
        {
            throw new InvalidOperationException("An expression of the release policy takes too long to match.", exception);
        }
    }

    private static string Describe(ReleaseSelection selection, ReleaseFinding found)
    {
        var tags = new JsonArray([.. found.Tags.Select(static tag => (JsonNode?)Shown(tag))]).ToJsonString();
        return selection.IsByDate
            ? string.Create(CultureInfo.InvariantCulture, $"selected tags {tags}, newer eligible releases without an APK: {found.SkippedCount}.")
            : $"eligible tags {tags}.";
    }

    /// <summary>Cuts text that a repository controls, so that one release cannot fill the report.</summary>
    private static string Shown(string text) => text.Length <= MaxShownLength ? text : text[..MaxShownLength] + "... (cut)";

    private string Label(ReleaseSource source) => _hasDetails
        ? string.Create(CultureInfo.InvariantCulture, $"Source {source.Position} {JsonValue.Create(Shown(source.Name)).ToJsonString()}")
        : string.Create(CultureInfo.InvariantCulture, $"Source {source.Position}");
}
