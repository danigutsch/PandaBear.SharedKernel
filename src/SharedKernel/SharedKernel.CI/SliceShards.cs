using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SharedKernel.CI;

/// <summary>Splits the selected test projects of a slice into the shards that run as separate jobs.</summary>
internal static class SliceShards
{
    /// <summary>
    /// Returns the shards of <paramref name="projects"/>: one when <paramref name="shardSeconds"/> is <see langword="null"/>,
    /// and otherwise as many as their measured test seconds need at that size, each project in one shard. A project without
    /// a measurement counts one second.
    /// </summary>
    // ponytail: the seconds of a shard are summed, but its test projects run in parallel, so a shard is never faster than its
    // longest project. Pack by the longest project and the sum over the cores if one project comes to dominate a shard.
    public static IReadOnlyList<IReadOnlyList<string>> Of(string root, IEnumerable<string> projects, int? shardSeconds)
    {
        string[] selected = [.. projects.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (shardSeconds is not { } size || selected.Length < 2)
        {
            return [selected];
        }

        var seconds = TestDurations.Read(root);
        return MutationShards.Pack([.. selected.Select(project => (project, seconds.GetValueOrDefault(project, 1)))], size);
    }

    /// <summary>
    /// Returns the test projects that a run of <paramref name="planned"/> covers: all of them, or those of
    /// <paramref name="shard"/> when it names one as <c>index/count</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The shard is given for several slices, or its count is not the number of shards.</exception>
    public static string[] Projects(string root, IReadOnlyList<SliceSelection> planned, IReadOnlyList<SliceConfiguration> configured, string? shard)
    {
        string[] projects = [.. planned.SelectMany(static slice => slice.Tests).Select(static test => test.Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (shard is null)
        {
            return projects;
        }

        // WHY: The selection job split the same projects of the same revision, so the shards are the same here.
        var shards = planned.Count == 1
            ? Of(root, projects, configured.Count == 0 ? null : configured[0].ShardSeconds)
            : throw new ArgumentException("--shard requires exactly one --slice.");
        var (index, count) = MutationShards.Parse(shard);
        return count == shards.Count
            ? [.. shards[index - 1]]
            : throw new ArgumentException(
                "--shard names " + shard + ", but the selection splits the slice " + planned[0].Name + " into " + shards.Count.ToString(CultureInfo.InvariantCulture) + ".");
    }

    /// <summary>Returns the name of a shard's job and evidence: the slice, and the index when the slice has several shards.</summary>
    public static string Id(string slice, string? shard) =>
        shard is null ? slice : slice + "-" + MutationShards.Parse(shard).Index.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Returns the JSON array of test jobs: for each required slice one entry, or one for each shard of a slice that the
    /// configuration splits, with the <c>id</c>, the <c>slice</c>, the <c>shard</c> as <c>index/count</c> or empty, and the
    /// <c>runner</c> of a slice that names one.
    /// </summary>
    public static string Matrix(string root, CiConfiguration configuration, IReadOnlyList<SliceSelection> slices)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var slice in slices.Where(static slice => slice.Required))
            {
                var configured = configuration.Slices.FirstOrDefault(candidate => candidate.Name == slice.Name);
                var count = Of(root, slice.Tests.Select(static test => test.Project), configured?.ShardSeconds).Count;
                for (var index = 1; index <= count; index++)
                {
                    var shard = count == 1 ? null : string.Create(CultureInfo.InvariantCulture, $"{index}/{count}");
                    writer.WriteStartObject();
                    writer.WriteString("id", Id(slice.Name, shard));
                    writer.WriteString("slice", slice.Name);
                    writer.WriteString("shard", shard ?? string.Empty);
                    if (configured?.Runner is { } runner)
                    {
                        writer.WriteString("runner", runner);
                    }

                    writer.WriteEndObject();
                }
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
