using System.Globalization;
using System.Text.Json;

namespace SharedKernel.CI;

/// <summary>Lists the jobs of a mutation run: one for each config file, or one for each shard of a config that is split.</summary>
internal static class MutationPlan
{
    /// <summary>
    /// Returns a JSON array with an object for each job: <c>config</c>, <c>shard</c> (<c>index/count</c>, or empty for a
    /// whole config), <c>name</c> and <c>directory</c>.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="mutation">The configured runs.</param>
    /// <param name="only">The one config file to plan, or <see langword="null"/> for all of them.</param>
    /// <exception cref="InvalidOperationException"><paramref name="only"/> is not configured, or a split config names no project.</exception>
    public static string Write(string root, MutationConfiguration mutation, string? only)
    {
        var configFiles = only is null ? mutation.ConfigFiles : mutation.ConfigFiles.Where(file => string.Equals(file, only, StringComparison.Ordinal)).ToArray();
        if (configFiles.Count == 0)
        {
            throw CiConfigurationFile.Invalid("--config names " + only + ", which is not in $.mutation.configFiles.");
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (var configFile in configFiles)
            {
                var count = MutationShards.Of(root, configFile, mutation.ShardSourceLines).Count;
                for (var index = 1; index <= count; index++)
                {
                    var shard = count == 1 ? string.Empty : index.ToString(CultureInfo.InvariantCulture) + "/" + count.ToString(CultureInfo.InvariantCulture);
                    writer.WriteStartObject();
                    writer.WriteString("config", configFile);
                    writer.WriteString("shard", shard);
                    writer.WriteString("name", Name(configFile) + (count == 1 ? string.Empty : "-" + shard.Replace("/", "-of-", StringComparison.Ordinal)));
                    writer.WriteString("directory", configFile[..Math.Max(0, configFile.LastIndexOf('/', StringComparison.Ordinal))]);
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Name(string configFile)
    {
        var name = configFile.EndsWith(".json", StringComparison.Ordinal) ? configFile[..^5] : configFile;
        return (name.StartsWith("tests/", StringComparison.Ordinal) ? name[6..] : name).Replace('/', '-');
    }
}
