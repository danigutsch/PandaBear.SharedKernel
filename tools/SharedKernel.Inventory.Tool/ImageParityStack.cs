using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Judges one stack directory against the parity contract: a compose file with services, an example file that documents its inputs, and persistence only as bind mounts under the data root.</summary>
internal static class ImageParityStack
{
    /// <summary>Returns every way the stack breaks the contract; an empty list means it satisfies it.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="stackPath">The repository-relative path of the stack directory.</param>
    /// <param name="section">The declared contract.</param>
    /// <param name="majors">The PostgreSQL major of each counterpart.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<List<ImageParityFinding>> Check(string directory, string stackPath, ImageParitySection section, IReadOnlyDictionary<string, int> majors, CancellationToken ct)
    {
        var stack = stackPath[(stackPath.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        var findings = new List<ImageParityFinding>();
        if (!Exists(directory, $"{stackPath}/.env.example"))
        {
            findings.Add(new(stack, null, "no .env.example: the stack's inputs are undocumented"));
        }

        Dictionary<string, string> values;
        YamlValue data;
        try
        {
            values = Exists(directory, $"{stackPath}/.env.example") ? ComposeEnvExample.Read(await EndpointFiles.ReadText(directory, $"{stackPath}/.env.example", ct).ConfigureAwait(false)) : [];
            data = ComposeYaml.Parse(await EndpointFiles.ReadText(directory, $"{stackPath}/compose.yaml", ct).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is IOException or FormatException)
        {
            findings.Add(new(stack, null, $"the stack cannot be read: {ex.Message}"));
            return findings;
        }

        if (data.Kind != YamlValueKind.Mapping)
        {
            findings.Add(new(stack, null, "compose.yaml did not parse to a mapping"));
            return findings;
        }

        if (ComposeYaml.IsSet(ComposeYaml.Get(data, "volumes")))
        {
            findings.Add(new(stack, null, $"declares named volumes; service data must be bind mounts under ${{{section.DataRootVariable}}}"));
        }

        var services = ComposeYaml.Get(data, "services");
        if (!ComposeYaml.IsSet(services) || services!.Kind != YamlValueKind.Mapping)
        {
            findings.Add(new(stack, null, "declares no services"));
            return findings;
        }

        foreach (var (name, service) in services.Entries)
        {
            findings.AddRange(ImageParityService.Check(stack, name.Text, service, values, section, majors));
        }

        return findings;
    }

    /// <summary>Returns whether the stack directory holds its compose file; a symbolic link counts as absent, because it is never followed.</summary>
    internal static bool HasCompose(string directory, string stackPath) => Exists(directory, $"{stackPath}/compose.yaml");

    private static bool Exists(string directory, string path)
    {
        try
        {
            return File.Exists(RepositoryPath.Parse(path).ResolveUnder(directory));
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
