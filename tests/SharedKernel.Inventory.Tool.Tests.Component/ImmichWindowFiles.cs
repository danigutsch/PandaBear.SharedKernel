using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes export reports, candidate lists and staged files in the shape the window check reads.</summary>
internal static class ImmichWindowFiles
{
    /// <summary>Builds one report record with the defaults of an export that succeeded.</summary>
    internal static JsonObject Record(string file, string? id, string? error = null, bool missing = false, bool sidecar = false)
        => new() { ["filename"] = file, ["uuid"] = id, ["error"] = error, ["missing"] = missing, ["sidecar_xmp"] = sidecar, ["sidecar_json"] = false };

    /// <summary>Writes a report and returns its path.</summary>
    internal static string Report(string root, string name, params JsonObject[] records)
    {
        var path = Path.Join(root, name);
        File.WriteAllText(path, new JsonArray([.. records.Select(static record => (JsonNode)record)]).ToJsonString());
        return path;
    }

    /// <summary>Writes a candidate list and returns its path.</summary>
    internal static string Candidates(string root, params string[] ids)
    {
        var path = Path.Join(root, "candidates.txt");
        File.WriteAllText(path, string.Concat(ids.Select(static id => id + "\n")));
        return path;
    }

    /// <summary>Stages a file and uploads its checksum to the fake, as a photograph that already reached the server.</summary>
    internal static string Uploaded(ImmichFixture f, string name, string content)
    {
        var path = ImmichSourceFiles.Write(f.Source, name, content);
        f.Server.Assets[ImmichSourceFiles.Checksum(path)] = false;
        return path;
    }

    /// <summary>Runs <c>photos verify-window</c> with the default declaration unless another is given.</summary>
    internal static async Task<(int ExitCode, string Output)> Verify(ImmichFixture f, string candidates, string[] reports, string output, string? declaration = null)
        => await f.RunWith(declaration ?? ImmichFixture.Declaration, ["photos", "verify-window", "--site", "{site}", "--candidates", candidates, "--reports", .. reports, "--out", output], CancellationToken.None);
}
