using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>Validates the declared external assets. Each message names the JSON path and the target of the entry.</summary>
internal static class ExternalEntryParser
{
    private const int MaxStripComponents = 2;
    private const int MaxAcceptedTrees = 8;
    private const string PathRule = "must be a relative path with '/' separators and without empty, '.', or '..' segments.";
    private const string ControlCharacterRule = "must not contain control characters.";

    private static readonly string[] ArchiveFormats = [ExternalArchive.Tar, ExternalArchive.TarGzip, ExternalArchive.TarXz, ExternalArchive.TarBzip2];
    private static readonly string[] ExecutableFormats = [ExternalExecutable.Raw, ExternalExecutable.Bzip2, ExternalExecutable.TarGzip, ExternalExecutable.Zip];

    /// <summary>Returns the validated entries, archives before executables.</summary>
    /// <param name="document">The configuration as read.</param>
    /// <param name="targets">How the file system of the home directory compares paths.</param>
    /// <exception cref="InvalidOperationException">An entry is invalid, or two targets of entries that one platform installs are equal or one is inside the other.</exception>
    public static IReadOnlyList<ExternalEntry> Parse(ExternalsConfigurationDocument document, StringComparer targets)
    {
        if (document.Version != 1)
        {
            throw new InvalidOperationException("$.version must be 1.");
        }

        var archives = (document.Archives ?? []).Select(static (entry, index) => Archive(Label("archives", index), entry));
        var executables = (document.Executables ?? []).Select(static (entry, index) => Executable(Label("executables", index), entry));
        (string Label, ExternalEntry Entry)[] entries = [.. archives, .. executables];
        RequireIndependentTargets(entries, targets);
        return [.. entries.Select(static item => item.Entry)];
    }

    private static string Label(string section, int index) => string.Create(CultureInfo.InvariantCulture, $"$.{section}[{index}]");

    private static (string Label, ExternalEntry Entry) Archive(string path, ExternalArchiveDocument? document)
    {
        var (label, target, url) = Common(path, document);
        RequireDigest(label, "treeSha256", document!.TreeSha256);
        RequireAcceptedTrees(label, document);
        if (document.StripComponents is < 0 or > MaxStripComponents)
        {
            throw Invalid(label, $"stripComponents must be from 0 to {MaxStripComponents}.");
        }

        RequireOneOf(label, "format", document.Format, ArchiveFormats);
        var ignored = document.IgnoredFiles ?? [];
        for (var index = 0; index < ignored.Length; index++)
        {
            RequirePath(label, string.Create(CultureInfo.InvariantCulture, $"ignoredFiles[{index}]"), ignored[index]);
        }

        return (label, new ExternalArchive
        {
            Target = target,
            Url = url,
            Sha256 = document.Sha256,
            Platform = document.Platform,
            LocalSource = document.LocalSource is null ? null : RequirePath(label, "localSource", document.LocalSource),
            TreeSha256 = document.TreeSha256,
            AcceptedTreeSha256 = [.. (document.AcceptedTreeSha256 ?? []).OfType<string>()],
            StripComponents = document.StripComponents,
            Format = document.Format,
            IgnoredFiles = [.. ignored.OfType<string>()],
        });
    }

    private static (string Label, ExternalEntry Entry) Executable(string path, ExternalExecutableDocument? document)
    {
        var (label, target, url) = Common(path, document);
        RequireDigest(label, "installedSha256", document!.InstalledSha256);
        RequireOneOf(label, "format", document.Format, ExecutableFormats);
        if (document.Format is ExternalExecutable.TarGzip or ExternalExecutable.Zip)
        {
            if (string.IsNullOrEmpty(document.Member) || document.Member.Any(char.IsControl))
            {
                throw Invalid(label, "member must be the name of an archive entry without control characters.");
            }
        }
        else if (document.Member is not null)
        {
            throw Invalid(label, "member is allowed only for tar.gz and zip.");
        }

        return (label, new ExternalExecutable
        {
            Target = target,
            Url = url,
            Sha256 = document.Sha256,
            Platform = document.Platform,
            InstalledSha256 = document.InstalledSha256,
            Format = document.Format,
            Member = document.Member ?? string.Empty,
        });
    }

    private static (string Label, RepositoryPath Target, Uri Url) Common(string path, ExternalAssetDocument? document)
    {
        if (document is null)
        {
            throw new InvalidOperationException($"{path} must be an object, not null.");
        }

        if (!RepositoryPath.TryParse(document.Target, out var target))
        {
            throw new InvalidOperationException($"{path}.target {PathRule} It is '{document.Target}'.");
        }

        if (document.Target.Any(char.IsControl))
        {
            throw new InvalidOperationException($"{path}.target {ControlCharacterRule}");
        }

        var label = $"{path} ({document.Target})";
        RequirePrintable(label, "url", document.Url);
        if (!Uri.TryCreate(document.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps || url.UserInfo.Length > 0)
        {
            throw Invalid(label, "url must be an absolute https address without user information.");
        }

        RequireDigest(label, "sha256", document.Sha256);
        RequireOneOf(label, "platform", document.Platform, ExternalPlatform.Ids);
        return (label, target, url);
    }

    private static void RequireIndependentTargets((string Label, ExternalEntry Entry)[] entries, StringComparer comparer)
    {
        Dictionary<string, List<ExternalEntry>> targets = new(comparer);
        foreach (var (label, entry) in entries)
        {
            var declared = targets.TryGetValue(entry.Target.Value, out var known) ? known : targets[entry.Target.Value] = [];
            if (declared.Exists(other => CanCoincide(other, entry)))
            {
                throw Invalid(label, "the target is declared more than once.");
            }

            declared.Add(entry);
        }

        foreach (var (label, entry) in entries)
        {
            var target = entry.Target.Value;
            for (var slash = target.LastIndexOf('/', StringComparison.Ordinal); slash > 0; slash = target[..slash].LastIndexOf('/', StringComparison.Ordinal))
            {
                if (targets.TryGetValue(target[..slash], out var parents) && parents.Find(other => CanCoincide(other, entry)) is { } parent)
                {
                    throw Invalid(label, $"the target is inside the target {parent.Target.Value}.");
                }
            }
        }
    }

    private static bool CanCoincide(ExternalEntry first, ExternalEntry second) =>
        first.Platform is null || second.Platform is null || string.Equals(first.Platform, second.Platform, StringComparison.Ordinal);

    private static void RequireAcceptedTrees(string label, ExternalArchiveDocument document)
    {
        if (document.AcceptedTreeSha256 is not { } accepted)
        {
            return;
        }

        if (accepted.Length is < 1 or > MaxAcceptedTrees)
        {
            throw Invalid(label, $"acceptedTreeSha256 must hold 1 to {MaxAcceptedTrees} values.");
        }

        HashSet<string> known = new(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < accepted.Length; index++)
        {
            var property = string.Create(CultureInfo.InvariantCulture, $"acceptedTreeSha256[{index}]");
            var digest = accepted[index] ?? string.Empty;
            RequireDigest(label, property, digest);
            if (string.Equals(digest, document.TreeSha256, StringComparison.OrdinalIgnoreCase))
            {
                throw Invalid(label, $"{property} must differ from treeSha256.");
            }

            if (!known.Add(digest))
            {
                throw Invalid(label, $"{property} is listed more than once.");
            }
        }
    }

    private static void RequireDigest(string label, string property, string value)
    {
        if (value.Length != 64 || !value.All(char.IsAsciiHexDigit))
        {
            throw Invalid(label, $"{property} must be 64 hexadecimal digits.");
        }
    }

    private static void RequireOneOf(string label, string property, string? value, IReadOnlyList<string> values)
    {
        if (value is not null && !values.Contains(value, StringComparer.Ordinal))
        {
            throw Invalid(label, $"{property} must be one of {string.Join(", ", values)}.");
        }
    }

    private static RepositoryPath RequirePath(string label, string property, string? value)
    {
        if (!RepositoryPath.TryParse(value, out var path))
        {
            throw Invalid(label, $"{property} {PathRule}");
        }

        RequirePrintable(label, property, value);
        return path;
    }

    private static void RequirePrintable(string label, string property, string value)
    {
        if (value.Any(char.IsControl))
        {
            throw Invalid(label, $"{property} {ControlCharacterRule}");
        }
    }

    private static InvalidOperationException Invalid(string label, string message) => new($"{label}: {message}");
}
