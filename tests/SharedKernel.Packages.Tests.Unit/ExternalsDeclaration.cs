using System.Text.Json;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// Expands a short declaration: <c>ARCHIVE</c> and <c>EXECUTABLE</c> stand for the required properties of a valid entry,
/// without those that follow the placeholder in the same object, and <c>DIGEST</c> for a valid digest.
/// </summary>
internal static class ExternalsDeclaration
{
    private const string Digest = "0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789abcdef";

    /// <summary>Writes the declaration as the configuration file of a temporary repository.</summary>
    public static TemporaryDirectory Repository(string json)
    {
        var directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, ".config"));
        File.WriteAllText(Path.Combine(directory.Path, ExternalsConfiguration.RelativePath), Expand(json));
        return directory;
    }

    /// <summary>Reads the declaration without validating its values.</summary>
    public static ExternalsConfigurationDocument Document(string json) =>
        JsonSerializer.Deserialize(Expand(json), ExternalsConfigurationJsonContext.Default.ExternalsConfigurationDocument).ShouldNotBeNull();

    /// <summary>Returns a declaration of one archive with <paramref name="count"/> different values in <c>acceptedTreeSha256</c>.</summary>
    public static string WithAcceptedTrees(int count)
    {
        var digests = Enumerable.Range(1, count).Select(static digit => $"\"{new string((char)('0' + digit), 64)}\"");
        return $$"""{"version":1,"archives":[{ARCHIVE,"acceptedTreeSha256":[{{string.Join(',', digests)}}]}]}""";
    }

    private static string Expand(string json)
    {
        json = Entry(json, "ARCHIVE", ("target", "share/tool"), ("url", "https://assets.test/a"), ("sha256", Digest), ("treeSha256", Digest));
        json = Entry(json, "EXECUTABLE", ("target", "bin/tool"), ("url", "https://assets.test/b"), ("sha256", Digest), ("installedSha256", Digest), ("format", "raw"));
        return json.Replace("DIGEST", Digest, StringComparison.Ordinal);
    }

    private static string Entry(string json, string placeholder, params (string Name, string Value)[] properties)
    {
        var start = json.IndexOf(placeholder, StringComparison.Ordinal);
        if (start < 0)
        {
            return json;
        }

        var given = json[start..].Split('}')[0];
        var added = properties.Where(property => !given.Contains($"\"{property.Name}\":", StringComparison.Ordinal))
            .Select(static property => $"\"{property.Name}\":\"{property.Value}\"");
        return json.Replace(placeholder, string.Join(',', added), StringComparison.Ordinal);
    }
}
