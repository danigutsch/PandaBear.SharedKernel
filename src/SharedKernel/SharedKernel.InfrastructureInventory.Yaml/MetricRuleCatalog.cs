using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;
using SharedKernel.Results;
using SharpYaml;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the native vmalert rule files mounted by the selected site.</summary>
public static class MetricRuleCatalog
{
    private static readonly UTF8Encoding Encoding = new(false, true);

    /// <summary>Reads alert and recording rules in filename and declaration order, retaining the native rule fields.</summary>
    /// <param name="root">The trusted site root.</param>
    /// <param name="directory">The declared relative directory of native YAML files.</param>
    /// <param name="token">Cancels file reads.</param>
    /// <exception cref="OperationCanceledException">The caller canceled the read.</exception>
    public static async Task<Result<JsonArray>> Read(string root, string directory, CancellationToken token)
    {
        try
        {
            var folder = RepositoryPath.Parse(directory).ResolveUnder(root);
            var rows = new JsonArray();
            var size = 0;
            foreach (var file in Directory.EnumerateFiles(folder, "*.yml").Order(StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                var name = Path.GetFileName(file);
                var path = RepositoryPath.Parse(directory + "/" + name).ResolveUnder(root);
                var body = await BoundedReader.ReadFile(path, 1024 * 1024, token).ConfigureAwait(false);
                if (body is null || (size += body.Length) > 16 * 1024 * 1024)
                {
                    return Result.Error<JsonArray>("The native rule files exceed the supported size.");
                }

                Append(rows, name, YamlDocumentReader.Read(Encoding.GetString(body)));
            }

            return Result.Ok(rows);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or ArgumentException
            or InvalidOperationException or YamlException)
        {
            return Result.Error<JsonArray>("The declared native alert rules could not be read.");
        }
    }

    private static void Append(JsonArray rows, string name, JsonNode document)
    {
        if (document["groups"] is not JsonArray groups)
        {
            throw new FormatException("Missing rule groups.");
        }

        foreach (var group in groups)
        {
            if (group?["rules"] is not JsonArray rules)
            {
                throw new FormatException("Missing rules.");
            }

            foreach (var rule in rules)
            {
                if (rule?.DeepClone() is not JsonObject row || (row["alert"] is null && row["record"] is null))
                {
                    throw new FormatException("Missing alert or recording rule name.");
                }

                row.Insert(0, "group", group["name"]?.GetValue<string>() ?? "?");
                row.Insert(0, "file", name);
                rows.Add((JsonNode)row);
            }
        }
    }
}
