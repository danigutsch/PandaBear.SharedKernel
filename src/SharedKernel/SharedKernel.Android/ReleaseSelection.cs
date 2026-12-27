using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.Android;

/// <summary>Selects releases as Obtainium does with the declared settings, and compares them with a pin.</summary>
internal sealed class ReleaseSelection
{
    private const int MaxExpressionLength = 4096;
    private const int MaxFiles = 256;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(200);

    private readonly Regex? _title;
    private readonly Regex? _asset;
    private readonly bool _isAssetInverted;
    private readonly bool _hasPrereleases;
    private readonly bool _canUseOlder;
    private readonly Regex _tagPin;
    private readonly Regex _assetPin;
    private readonly Regex? _titlePin;
    private readonly string[] _expected;
    private readonly string[] _rejected;
    private readonly int _captureWindow;
    private readonly int _recordedWindow;

    /// <summary>Reads the settings and the pin of an app.</summary>
    /// <exception cref="InvalidOperationException">The pin or an expression is invalid.</exception>
    /// <exception cref="NotSupportedException">A filter of the app needs backtracking, or a setting of the app is not evaluated. The message names its path and no value.</exception>
    public ReleaseSelection(JsonObject managed, JsonObject pin, ReleaseSettings settings, int position)
    {
        var label = ReleasePolicy.Label(position);
        var app = string.Create(CultureInfo.InvariantCulture, $"$.apps[{position - 1}]");
        var pinned = $"$.pins[name of {app}]";
        if (ManagedAppSettings.NotEvaluated(managed) is { } setting)
        {
            throw new NotSupportedException($"the setting at {app}.obtainium.{setting} is not one that this check applies");
        }

        _title = Expression(StrictJson.Text(managed, "filterReleaseTitlesByRegEx"), label, app + ".obtainium.filterReleaseTitlesByRegEx", isFilter: true);
        _asset = Expression(StrictJson.Text(managed, "apkFilterRegEx"), label, app + ".obtainium.apkFilterRegEx", isFilter: true);
        _isAssetInverted = StrictJson.Switch(managed, "invertAPKFilter") == true;
        _hasPrereleases = StrictJson.Switch(managed, "includePrereleases") == true;
        _canUseOlder = StrictJson.Switch(managed, "fallbackToOlderReleases") == true;
        IsByDate = StrictJson.Text(managed, "sortMethodChoice") == "date";
        _tagPin = Expression(StrictJson.RequiredText(pin, "tag", label), label, pinned + ".tag")!;
        _assetPin = Expression(@"\A(?:" + StrictJson.RequiredText(pin, "asset", label) + @")\z", label, pinned + ".asset")!;
        _titlePin = Expression(StrictJson.Text(pin, "title"), label, pinned + ".title");
        _expected = Tags(pin, "want", label);
        _rejected = Tags(pin, "reject", label);

        var own = pin["window"] is null ? (int?)null : StrictJson.Number(pin, "window") ?? 0;
        if (own is < 1 or > ReleaseSettings.MaxWindow)
        {
            throw new InvalidOperationException($"{label}: the window of a pin must be from 1 to 100.");
        }

        Window = own ?? settings.Window;
        _captureWindow = settings.CaptureWindow;
        _recordedWindow = own ?? settings.CaptureWindow;
    }

    /// <summary>Gets the number of releases to request.</summary>
    public int Window { get; }

    /// <summary>Gets a value indicating whether Obtainium takes the newest release. With another order every eligible release counts.</summary>
    public bool IsByDate { get; }

    /// <summary>Compares the published releases with the pin.</summary>
    /// <exception cref="InvalidOperationException">The list is not a GitHub release list.</exception>
    public ReleaseFinding CheckPublished(JsonArray releases) => Check(Candidates(releases, Window), Window);

    /// <summary>Compares the recorded releases with the pin, the expected tags and the rejected tags.</summary>
    /// <exception cref="InvalidOperationException">The list is not a GitHub release list.</exception>
    public ReleaseFinding CheckRecorded(JsonArray releases)
    {
        // WHY: A rejected tag counts within the window that the lists were recorded for, also when a pin has a smaller window of its own.
        var candidates = Candidates(releases, Math.Max(_captureWindow, _recordedWindow));
        var found = Check(candidates, _recordedWindow);
        return found switch
        {
            { Tags.Count: 0 } => found,
            { Problem: null } when !found.Tags.SequenceEqual(_expected, StringComparer.Ordinal) => found with { Problem = "the selected tags differ from the expected tags" },
            { Problem: null } when candidates.Any(candidate => candidate is { Position: var position, Assets.Length: > 0 } && position <= _captureWindow && _rejected.Contains(candidate.Tag, StringComparer.Ordinal)) =>
                found with { Problem = "a rejected tag is eligible" },
            _ => found,
        };
    }

    private ReleaseFinding Check(List<ReleaseCandidate> candidates, int window)
    {
        List<string> tags = [];
        var skipped = 0;
        string? problem = null;
        foreach (var candidate in candidates.Where(candidate => candidate.Position <= window))
        {
            if (candidate.Assets.Length > 0)
            {
                tags.Add(candidate.Tag);
                problem ??= Problem(candidate);
            }
            else
            {
                skipped++;
            }

            if (IsByDate && (candidate.Assets.Length > 0 || !_canUseOlder))
            {
                break;
            }
        }

        return new ReleaseFinding(tags, skipped, tags.Count == 0 ? "no eligible release has a matching APK" : problem);
    }

    private string? Problem(ReleaseCandidate candidate) => true switch
    {
        _ when !_tagPin.IsMatch(candidate.Tag) => "a selected tag is outside its pin",
        _ when _titlePin?.IsMatch(candidate.Title) == false => "a selected title is outside its pin",
        _ when !candidate.Assets.All(_assetPin.IsMatch) => "an APK file name is outside its pin",
        _ => null,
    };

    /// <summary>Returns the releases that pass the filters, with their position among the releases that are not drafts.</summary>
    private List<ReleaseCandidate> Candidates(JsonArray releases, int horizon)
    {
        const string description = "A release";
        List<ReleaseCandidate> candidates = [];
        HashSet<string> tags = new(StringComparer.Ordinal);
        var position = 0;
        foreach (var release in releases.Select(static release => release as JsonObject ?? throw new InvalidOperationException($"{description} must be an object.")))
        {
            if (position == horizon)
            {
                break;
            }

            if (Required(release, "draft"))
            {
                continue;
            }

            position++;
            var title = StrictJson.Text(release, "name") ?? string.Empty;

            // WHY: Obtainium applies the filter to the trimmed title, and to the tag when there is no title.
            var filtered = string.IsNullOrWhiteSpace(title) ? StrictJson.Text(release, "tag_name") ?? string.Empty : title;
            if ((Required(release, "prerelease") && !_hasPrereleases) || _title?.IsMatch(filtered.Trim()) == false)
            {
                continue;
            }

            var tag = StrictJson.RequiredText(release, "tag_name", description);
            if (!tags.Add(tag))
            {
                throw new InvalidOperationException("Two releases have the same tag.");
            }

            candidates.Add(new ReleaseCandidate(position, tag, title, Assets(release, description)));
        }

        return candidates;
    }

    private string[] Assets(JsonObject release, string description)
    {
        string[] files =
        [
            .. (release["assets"] as JsonArray ?? throw new InvalidOperationException($"{description} needs assets."))
                .Select(asset => StrictJson.RequiredText(asset as JsonObject ?? [], "name", description))
                .Where(static name => name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)),
        ];
        return files.Length <= MaxFiles
            ? [.. files.Where(name => _asset is null || _asset.IsMatch(name) != _isAssetInverted)]
            : throw new InvalidOperationException($"{description} has more than 256 APK files.");
    }

    private static bool Required(JsonObject release, string name) =>
        StrictJson.Switch(release, name) ?? throw new InvalidOperationException($"A release needs {name}.");

    private static string[] Tags(JsonObject pin, string name, string label) =>
        pin[name] is JsonArray tags && tags.All(static tag => tag is JsonValue value && value.TryGetValue<string>(out _))
            ? [.. tags.Select(static tag => tag!.GetValue<string>())]
            : throw new InvalidOperationException($"{label}: a pin needs a list of tags in {name}.");

    private static Regex? Expression(string? pattern, string label, string path, bool isFilter = false)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return null;
        }

        if (pattern.Length > MaxExpressionLength)
        {
            throw new InvalidOperationException($"{label}: the expression at {path} is longer than 4096 characters.");
        }

        try
        {
            return new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, MatchTimeout);
        }
        catch (NotSupportedException) when (isFilter)
        {
            throw new NotSupportedException($"the expression at {path} needs backtracking");
        }
        catch (Exception exception) when (exception is RegexParseException or NotSupportedException)
        {
            // WHY: The message of the parser repeats the expression.
            throw new InvalidOperationException($"{label}: the expression at {path} is not valid. Lookarounds, backreferences and atomic groups are not supported.");
        }
    }
}
