using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>A declaration with three apps, and an export that knows two of them.</summary>
internal static class ImportSamples
{
    private const string Declaration = """
        { "version": 1, "apps": [
          { "name": "First", "source": "https://github.com/example/first", "obtainium": { "apkFilterRegEx": "arm64", "allowIdChange": true } },
          { "name": "New", "source": "https://github.com/example/new?tab=a b" },
          { "name": "Second", "source": "https://github.com/example/second/" } ] }
        """;

    private const string Export = """
        { "apps": [
          { "id": "org.example.second", "url": "https://github.com/example/second", "author": "example", "name": "old", "pinned": true, "categories": ["a"], "additionalSettings": "{\"custom\":7,\"trackOnly\":true}", "latestVersion": "9" },
          { "id": "org.example.first", "url": "https://GITHUB.com/example/first/", "author": "example", "name": "old", "preferredApkIndex": 2, "additionalSettings": "" },
          { "id": "org.example.other", "url": "https://github.com/example/other", "author": "example", "name": "other" } ],
          "settings": null }
        """;

    /// <summary>Merges a declaration with an export.</summary>
    public static ObtainiumImport Create(string declaration = Declaration, string export = Export) =>
        ObtainiumImport.Create(Encoding.UTF8.GetBytes(declaration), Encoding.UTF8.GetBytes(export));

    /// <summary>Returns the apps of the import file.</summary>
    public static JsonObject[] Apps(ObtainiumImport import) => [.. JsonNode.Parse(import.ToImportFile())!["apps"]!.AsArray().Select(static app => app!.AsObject())];

    /// <summary>Merges a declaration with an export.</summary>
    public static string[] Links(int limit) => [.. JsonNode.Parse(Create().ToLinkFile(limit))!["links"]!.AsArray().Select(static link => link!.GetValue<string>())];
}
