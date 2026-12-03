using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedKernel.Repositories;

/// <summary>Validates an owner-supplied local tool manifest without restoring or invoking its tools.</summary>
internal static partial class ScaffoldToolManifest
{
    /// <summary>The native local tool manifest path relative to the repository root.</summary>
    internal const string Path = ".config/dotnet-tools.json";

    /// <summary>Reads a bounded UTF-8 manifest and preserves its content with LF line endings.</summary>
    /// <exception cref="InvalidOperationException">The source is unreadable or has invalid manifest fields.</exception>
    internal static async Task<string> Read(string source, CancellationToken cancellationToken)
    {
        var text = await BaselinePlanner.ReadSourceText(System.IO.Path.GetFullPath(source), Path, source, cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            Validate(document.RootElement);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"{Path}: supply valid UTF-8 JSON with unique properties.", exception);
        }

        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static void Validate(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version)
            || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema) || schema != 1
            || !root.TryGetProperty("isRoot", out var isRoot) || isRoot.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidOperationException($"{Path}: the tool manifest requires version 1 and a boolean isRoot.");
        }

        if (!root.TryGetProperty("tools", out var tools) || tools.ValueKind != JsonValueKind.Object || tools.GetPropertyCount() == 0)
        {
            throw new InvalidOperationException($"{Path}: supply at least one pinned tool.");
        }

        HashSet<string> packages = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> commands = new(StringComparer.OrdinalIgnoreCase);
        foreach (var package in tools.EnumerateObject())
        {
            if (!NuGetTrialProps.IsPackageId(package.Name) || !PackageIdPattern().IsMatch(package.Name) || !packages.Add(package.Name))
            {
                throw new InvalidOperationException($"{Path}: each tool needs a unique NuGet package ID.");
            }

            ValidatePackage(package.Value, commands);
        }
    }

    private static void ValidatePackage(JsonElement package, HashSet<string> commands)
    {
        if (package.ValueKind != JsonValueKind.Object || !package.TryGetProperty("version", out var version)
            || version.ValueKind != JsonValueKind.String || !IsExactVersion(version.GetString()!))
        {
            throw new InvalidOperationException($"{Path}: each tool needs an exact NuGet version.");
        }

        if (package.TryGetProperty("rollForward", out var rollForward) && rollForward.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidOperationException($"{Path}: rollForward must be a boolean.");
        }

        if (!package.TryGetProperty("commands", out var names) || names.ValueKind != JsonValueKind.Array || names.GetArrayLength() == 0)
        {
            throw new InvalidOperationException($"{Path}: each tool needs at least one command.");
        }

        foreach (var name in names.EnumerateArray())
        {
            if (name.ValueKind != JsonValueKind.String || name.GetString() is not { Length: > 0 } command
                || !IsCommandName(command) || !commands.Add(command))
            {
                throw new InvalidOperationException($"{Path}: supply unique portable command names.");
            }
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_]+(?:[.-][A-Za-z0-9_]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PackageIdPattern();

    private static bool IsCommandName(string name) =>
        name is not ("." or "..") && !name.Any(static c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '/' or '\\' or ':' or '<' or '>' or '"' or '|' or '?' or '*');

    private static bool IsExactVersion(string version)
    {
        if (!NuGetTrialProps.IsLiteralVersion(version))
        {
            return false;
        }

        var metadata = version.Split('+', 2);
        var release = metadata[0].Split('-', 2);
        var components = release[0].Split('.');
        return components.Length <= 4 && components.All(static part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            && (release.Length == 1 || ValidLabels(release[1], allowLeadingZeros: false))
            && (metadata.Length == 1 || ValidLabels(metadata[1], allowLeadingZeros: true));
    }

    private static bool ValidLabels(string suffix, bool allowLeadingZeros) => suffix.Split('.').All(label =>
        label.Length > 0 && label.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-')
        && (allowLeadingZeros || label.Length == 1 || label[0] != '0' || !label.All(char.IsAsciiDigit)));
}
