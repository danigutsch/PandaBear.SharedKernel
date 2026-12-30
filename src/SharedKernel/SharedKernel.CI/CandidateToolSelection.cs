using System.Text.Json;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>Selects the tools of a .NET tool manifest that a pinned candidate supplies.</summary>
internal static class CandidateToolSelection
{
    private const string ToolPrefix = "PandaBear.SharedKernel.";
    private const int MaxManifestBytes = 1024 * 1024;

    private static readonly JsonDocumentOptions ManifestOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Returns the ID and the package file of each selected tool, in the order of the manifest.</summary>
    /// <exception cref="InvalidOperationException">A tool is missing in the manifest or the pin, or the two disagree on its version.</exception>
    public static async Task<List<(string Id, string Package)>> Read(CandidateToolRequest request, CandidatePin pin, CancellationToken ct)
    {
        var declared = await ReadManifest(request.Manifest, ct).ConfigureAwait(false);
        foreach (var tool in request.Tools)
        {
            if (!declared.ContainsKey(tool))
            {
                throw new InvalidOperationException($"{request.Manifest} does not declare the tool {ControlCharacters.Escape(tool)}.");
            }
        }

        List<(string Id, string Package)> tools = [];
        foreach (var (id, version) in declared)
        {
            if (request.Tools.Count == 0 ? !id.StartsWith(ToolPrefix, StringComparison.OrdinalIgnoreCase) : !request.Tools.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.Equals(version, pin.PackageVersion, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"{request.Manifest} has {ControlCharacters.Escape(id)} {ControlCharacters.Escape(version)}, but the pin has {pin.PackageVersion}.");
            }

            var package = pin.PackageSha256.Keys.FirstOrDefault(name => string.Equals(name, $"{id}.{pin.PackageVersion}.nupkg", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"The pin {request.Staging.Pin} has no package of the tool {ControlCharacters.Escape(id)}.");
            tools.Add((id, package));
        }

        return tools.Count > 0 ? tools : throw new InvalidOperationException($"{request.Manifest} declares no tool whose package ID starts with {ToolPrefix}");
    }

    private static async Task<OrderedDictionary<string, string>> ReadManifest(string path, CancellationToken ct)
    {
        using var content = new MemoryStream(await BoundedFile.Read(path, MaxManifestBytes, "The tool manifest " + path, ct).ConfigureAwait(false));
        OrderedDictionary<string, string> tools = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = await JsonDocument.ParseAsync(content, ManifestOptions, ct).ConfigureAwait(false);
            foreach (var tool in document.RootElement.GetProperty("tools").EnumerateObject())
            {
                tools[tool.Name] = tool.Value.GetProperty("version").GetString() ?? throw new KeyNotFoundException("A version is null.");
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"{path} is not a valid tool manifest: {exception.Message}", exception);
        }

        return tools;
    }
}
