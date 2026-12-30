using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Workstation;

/// <summary>Reads and validates the file of a <see cref="WorkstationConfiguration"/>.</summary>
internal static class WorkstationConfigurationFile
{
    private const string RelativePath = WorkstationConfiguration.RelativePath;

    /// <summary>Reads the file without checking who can change it.</summary>
    public static async Task<WorkstationDocument> Read(string root, CancellationToken cancellationToken) => Validated(await JsonConfigurationFile.Read(
        root, RelativePath, WorkstationJsonContext.Default.WorkstationDocument, cancellationToken).ConfigureAwait(false));

    /// <summary>Reads the file only when no other account can change it.</summary>
    /// <exception cref="InvalidOperationException">The file is missing, too large, or not valid, or another account can change it.</exception>
    public static async Task<WorkstationDocument> ReadTrusted(string root, CancellationToken cancellationToken)
    {
        byte[]? content;
        try
        {
            content = await TrustedConfigurationFile.Read(root, RelativePath, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception) when (!File.Exists(Path.Join(root, RelativePath)))
        {
            throw new InvalidOperationException($"{RelativePath} does not exist.", exception);
        }

        return content is null
            ? throw new InvalidOperationException($"{RelativePath} is larger than 1 MiB.")
            : Validated(JsonConfigurationFile.Parse(content, RelativePath, WorkstationJsonContext.Default.WorkstationDocument));
    }

    private static WorkstationDocument Validated(WorkstationDocument document)
    {
        if (document.Version != 1)
        {
            throw new InvalidOperationException($"{RelativePath}: $.version must be 1.");
        }

        foreach (var (section, problem) in document.Problems())
        {
            if (problem is not null)
            {
                throw new InvalidOperationException($"{RelativePath}: $.{section}.{problem}");
            }
        }

        return document;
    }
}
