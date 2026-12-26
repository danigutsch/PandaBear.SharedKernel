using System.Globalization;

namespace SharedKernel.Sandbox;

/// <summary>
/// Merges Git settings into the environment of an agent settings file. Git reads <c>GIT_CONFIG_COUNT</c> pairs of <c>GIT_CONFIG_KEY_n</c> and
/// <c>GIT_CONFIG_VALUE_n</c>.
/// </summary>
internal static class GitConfigurationMerger
{
    private const string CountName = "GIT_CONFIG_COUNT";
    private const string KeyPrefix = "GIT_CONFIG_KEY_";
    private const string ValuePrefix = "GIT_CONFIG_VALUE_";
    private const int MaxCount = 10000;

    /// <summary>Gives every pair of the file with a declared key the declared value, and appends a pair for each key that the file lacks.</summary>
    /// <param name="document">The settings file.</param>
    /// <param name="wanted">The Git settings.</param>
    /// <param name="changes">Receives the edits.</param>
    /// <exception cref="InvalidOperationException">The count of the file is not usable, or an appended pair would replace a variable that the count leaves out.</exception>
    public static void Merge(ISandboxSettingsDocument document, IReadOnlyDictionary<string, string> wanted, List<SettingsChange> changes)
    {
        if (wanted.Count == 0)
        {
            return;
        }

        var location = document.LocationOf(SandboxSetting.Environment);
        var count = ReadCount(document, location);
        var next = count;
        foreach (var (key, value) in wanted)
        {
            var places = Enumerable.Range(0, count)
                .Where(index => key.Equals(Read(document, Name(KeyPrefix, index)), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            foreach (var name in places.Select(static index => Name(ValuePrefix, index)).Where(name => Read(document, name) != value))
            {
                document.SetEnvironmentVariable(name, value);
                changes.Add(new SettingsChange(SettingsChangeKind.Set, $"{location}.{name}", key));
            }

            if (places.Length == 0)
            {
                Append(document, location, Name(KeyPrefix, next), key);
                Append(document, location, Name(ValuePrefix, next), value);
                changes.Add(new SettingsChange(SettingsChangeKind.Add, $"{location}.{Name(KeyPrefix, next)}", key));
                next++;
            }
        }

        if (next != count)
        {
            document.SetEnvironmentVariable(CountName, next.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static int ReadCount(ISandboxSettingsDocument document, string location)
    {
        if (!document.TryGetEnvironmentVariable(CountName, out var text))
        {
            return 0;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count <= MaxCount
            ? count
            : throw new InvalidOperationException($"{document.Name}: {location}.{CountName} must be the text of a number up to {MaxCount}.");
    }

    private static string? Read(ISandboxSettingsDocument document, string name) => document.TryGetEnvironmentVariable(name, out var value) ? value : null;

    private static void Append(ISandboxSettingsDocument document, string location, string name, string value)
    {
        if (document.TryGetEnvironmentVariable(name, out _))
        {
            throw new InvalidOperationException($"{document.Name}: {location}.{name} is outside {CountName} and would be replaced. Remove it or correct the count.");
        }

        document.SetEnvironmentVariable(name, value);
    }

    private static string Name(string prefix, int index) => prefix + index.ToString(CultureInfo.InvariantCulture);
}
