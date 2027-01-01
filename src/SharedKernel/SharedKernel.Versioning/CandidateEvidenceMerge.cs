using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Versioning;

/// <summary>
/// Merges the per-platform results that <c>consume-candidate</c> recorded in separate evidence files into a candidate
/// manifest, so a consumer pin does not carry hand-edited results.
/// </summary>
internal static class CandidateEvidenceMerge
{
    private static readonly string[] PlatformResults =
    [
        "linuxPackageConsumption",
        "windowsPackageConsumption",
        "linuxNativeAot",
        "windowsNativeAot",
    ];

    private static readonly string[] Identity = ["libraryRevision", "libraryDirty", "packageVersion"];

    /// <exception cref="ArgumentException">
    /// An evidence file describes another candidate, or records a failed platform result. Nothing is written.
    /// </exception>
    public static async Task Run(string candidate, IReadOnlyList<string> evidenceFiles, string destination, TextWriter output, CancellationToken ct)
    {
        var merged = await Read(candidate, ct).ConfigureAwait(false);
        foreach (var file in evidenceFiles)
        {
            var evidence = await Read(file, ct).ConfigureAwait(false);
            foreach (var key in Identity.Append("packageSha256"))
            {
                if (merged[key]?.ToJsonString() != evidence[key]?.ToJsonString())
                {
                    throw new ArgumentException($"Evidence {file} does not describe the candidate: {key} differs.");
                }
            }

            foreach (var key in PlatformResults)
            {
                var result = evidence[key]?.GetValue<string>();
                if (result == "failed")
                {
                    throw new ArgumentException($"Evidence {file} records {key} as failed.");
                }

                if (result == "passed")
                {
                    merged[key] = result;
                    if (evidence[key + "Frameworks"] is { } frameworks)
                    {
                        merged[key + "Frameworks"] = frameworks.DeepClone();
                    }

                    await output.WriteLineAsync($"{key}: passed".AsMemory(), CancellationToken.None).ConfigureAwait(false);
                }
            }
        }

        new CandidateManifest(merged).Save(destination);
    }

    // Evidence travels without the packages, so the package files cannot be hashed here; the recorded hashes must match.
    private static async Task<JsonObject> Read(string path, CancellationToken ct) =>
        JsonNode.Parse(await BoundedReader.ReadAllText(path, BoundedReader.ReportFileLimit, ct).ConfigureAwait(false))?.AsObject()
            ?? throw new ArgumentException($"Candidate manifest is empty: {path}.");
}
