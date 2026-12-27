using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>The apps and the pins of a release policy.</summary>
internal sealed class ReleasePolicy
{
    private const int MaxApps = 1024;

    // WHY: Obtainium stores the type of a source under these names.
    private const string GitHub = "GitHub";
    private const string FDroid = "FDroid";

    private ReleasePolicy(IReadOnlyList<ReleaseSource> sources) => Sources = sources;

    /// <summary>Gets the apps in the order of the policy.</summary>
    public IReadOnlyList<ReleaseSource> Sources { get; }

    /// <summary>Reads a policy.</summary>
    /// <exception cref="InvalidOperationException">The policy is invalid.</exception>
    public static ReleasePolicy Parse(ReadOnlySpan<byte> content, ReleaseSettings settings)
    {
        const string description = "The release policy";
        var policy = StrictJson.ParseObject(content, description);
        if (StrictJson.Number(policy, "version") != 1 || policy["apps"] is not JsonArray { Count: > 0 and <= MaxApps } apps || policy["pins"] is not JsonObject pins)
        {
            throw new InvalidOperationException($"{description} needs version 1, 1 to 1024 apps, and pins.");
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        HashSet<string> addresses = new(StringComparer.Ordinal);
        HashSet<string> pinnable = new(StringComparer.Ordinal);
        List<ReleaseSource> sources = [];
        for (var index = 0; index < apps.Count; index++)
        {
            var label = Label(index + 1);
            var app = apps[index] as JsonObject ?? throw new InvalidOperationException($"{label} must be an object.");
            var name = StrictJson.RequiredText(app, "name", label);
            var address = StrictJson.RequiredText(app, "source", label);
            if (!addresses.Add(SourceUrl.Normalize(address, label)) || !names.Add(name))
            {
                throw new InvalidOperationException($"{label}: the name or the source is used twice.");
            }

            Uri source = new(address, UriKind.Absolute);
            sources.Add(Source(index + 1, name, source, app, pins[name] as JsonObject, settings, label));
            if (SourceType(source) == GitHub)
            {
                pinnable.Add(name);
            }
        }

        var acknowledged = Acknowledged(policy, sources);
        return pins.All(pin => pinnable.Contains(pin.Key))
            ? new ReleasePolicy([.. sources.Select(source => source with { IsAcknowledged = acknowledged.Contains(source.Name) })])
            : throw new InvalidOperationException($"{description} holds a pin without a GitHub app.");
    }

    /// <summary>Names an app by its position, because its name is private.</summary>
    public static string Label(int position) => string.Create(CultureInfo.InvariantCulture, $"App {position} of the release policy");

    /// <summary>Reads the names of the apps whose source may stay unsupported. Any other name is an error, so that an entry does not outlive its reason.</summary>
    private static HashSet<string> Acknowledged(JsonObject policy, List<ReleaseSource> sources)
    {
        const string member = "acknowledgedUnsupported";
        HashSet<string> acknowledged = new(StringComparer.Ordinal);
        if (!policy.ContainsKey(member))
        {
            return acknowledged;
        }

        var names = policy[member] as JsonArray ?? throw new InvalidOperationException($"The release policy: $.{member} must be a list of app names.");
        for (var index = 0; index < names.Count; index++)
        {
            if (names[index] is not JsonValue value || !value.TryGetValue<string>(out var name)
                || !sources.Any(source => source.Endpoint is null && source.Name == name) || !acknowledged.Add(name))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The release policy: $.{member}[{index}] must name an unsupported app, once."));
            }
        }

        return acknowledged;
    }

    private static ReleaseSource Source(int position, string name, Uri address, JsonObject app, JsonObject? pin, ReleaseSettings settings, string label)
    {
        if (address.Scheme != Uri.UriSchemeHttps || !address.IsDefaultPort)
        {
            throw new InvalidOperationException($"{label}: the source must be an https address without a port.");
        }

        var managed = ManagedAppSettings.Read(app, label);
        var segments = address.AbsolutePath.Trim('/').Split('/');
        var type = SourceType(address);
        if (type is not null && managed["overrideSource"] is not null && StrictJson.Text(managed, "overrideSource") != type)
        {
            // WHY: Obtainium then reads the same address with the other type, which selects its files by other rules than this check.
            return new ReleaseSource(position, name, Endpoint: null, Problem: string.Create(CultureInfo.InvariantCulture, $"$.apps[{position - 1}].obtainium.overrideSource selects another source type"));
        }

        switch (type)
        {
            case GitHub:
                if (segments is not [var owner, var repository, ..] || !IsSegment(owner) || !IsSegment(repository) || pin?["releases"] is not JsonArray recorded)
                {
                    throw new InvalidOperationException($"{label}: a GitHub source needs an owner, a repository, and a pin with releases.");
                }

                try
                {
                    ReleaseSelection selection = new(managed, pin, settings, position);
                    return new ReleaseSource(
                        position, name,
                        new Uri(string.Create(CultureInfo.InvariantCulture, $"https://api.github.com/repos/{owner}/{repository}/releases?per_page={selection.Window}")),
                        selection, recorded);
                }
                catch (NotSupportedException exception)
                {
                    // WHY: Obtainium accepts such a setting, so it is no error of the policy, and the other apps can still be checked.
                    return new ReleaseSource(position, name, Endpoint: null, Problem: exception.Message);
                }

            case FDroid:
                return StorePackage(segments) is { } package
                    ? new ReleaseSource(position, name, new Uri("https://f-droid.org/api/v1/packages/" + package), Package: package)
                    : throw new InvalidOperationException($"{label}: the path of an F-Droid source must be packages/<package>, with an optional language before it.");
            default:
                return new ReleaseSource(position, name, Endpoint: null);
        }
    }

    /// <summary>Returns the type that Obtainium gives an address by its host, or <see langword="null"/> when this check does not know it.</summary>
    private static string? SourceType(Uri address) => address.IdnHost switch
    {
        "github.com" or "www.github.com" => GitHub,
        "f-droid.org" or "www.f-droid.org" => FDroid,
        _ => null,
    };

    /// <summary>Returns the package of an F-Droid address, or <see langword="null"/>.</summary>
    /// <remarks>
    /// Obtainium takes the segment after <c>packages</c> and drops the rest. More segments are refused here, so that a reader of the policy cannot take the
    /// last one for the package.
    /// </remarks>
    private static string? StorePackage(string[] segments) => segments switch
    {
        ["packages", var package] when IsSegment(package) => package,
        [var language, "packages", var package] when IsSegment(language) && IsSegment(package) => package,
        _ => null,
    };

    private static bool IsSegment(string value) =>
        value.Length is > 0 and <= 255 && value is not ("." or "..") && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
}
