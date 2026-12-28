using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>
/// Reads and validates <c>.config/sharedkernel-secrets-registry.json</c>, the declaration of every credential that a
/// repository is supposed to hold. The file is strict JSON with <c>"version": 1</c>; errors name the file and the JSON path
/// of the problem.
/// </summary>
internal static class RegistryFile
{
    /// <summary>The registry path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-secrets-registry.json";

    private const int MaxKeyLength = 128;

    private static readonly RegistryJsonContext Written = new(new JsonSerializerOptions(RegistryJsonContext.Default.Options)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    });

    /// <summary>Reads the declared credentials under <paramref name="root"/> in the order the file lists them, without following symbolic links.</summary>
    /// <exception cref="InvalidOperationException">The file is missing, larger than 1 MiB, not valid version 1, or an entry is invalid.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    public static async Task<IReadOnlyList<RegistryCredential>> Read(string root, CancellationToken cancellationToken)
    {
        var configuration = await JsonConfigurationFile
            .Read(root, RelativePath, RegistryJsonContext.Default.RegistryConfiguration, cancellationToken)
            .ConfigureAwait(false);
        if (configuration.Version != 1)
        {
            throw Invalid("$.version must be 1.");
        }

        List<RegistryCredential> credentials = [];
        Dictionary<(string File, string Key), int> seen = [];
        for (var index = 0; index < configuration.Credentials.Length; index++)
        {
            var credential = ParseCredential(index, configuration.Credentials[index]);
            if (!seen.TryAdd((credential.File.Value, credential.Key), index))
            {
                throw Invalid(string.Create(CultureInfo.InvariantCulture, $"$.credentials[{index}] declares the key of $.credentials[{seen[(credential.File.Value, credential.Key)]}] again."));
            }

            credentials.Add(credential);
        }

        return credentials;
    }

    /// <summary>
    /// Records <paramref name="date"/> as the day the value of the entry at <paramref name="index"/> last changed, and replaces the file in one step.
    /// The file is written again as indented JSON, without the properties that have no value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file is missing or no longer valid.</exception>
    /// <exception cref="IOException">The file cannot be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task RecordChange(string root, int index, string date, CancellationToken cancellationToken)
    {
        var configuration = await JsonConfigurationFile
            .Read(root, RelativePath, RegistryJsonContext.Default.RegistryConfiguration, cancellationToken)
            .ConfigureAwait(false);
        var credentials = (RegistryCredentialConfiguration[])configuration.Credentials.Clone();
        credentials[index] = credentials[index] with { LastChanged = date };
        var updated = configuration with { Credentials = credentials };
        await AtomicFile.Replace(
            Path.Join(root, RelativePath),
            async (stream, token) =>
            {
                await JsonSerializer.SerializeAsync(stream, updated, Written.RegistryConfiguration, token).ConfigureAwait(false);
                stream.WriteByte((byte)'\n');
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static RegistryCredential ParseCredential(int index, RegistryCredentialConfiguration? entry)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"$.credentials[{index}]");

        // WHY: RespectNullableAnnotations does not cover array elements.
        if (entry?.Key is null || entry.File is null)
        {
            throw Invalid($"{path} must be an object with key and file.");
        }

        if (entry.Key.Length is 0 or > MaxKeyLength || !entry.Key.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
        {
            throw Invalid(string.Create(CultureInfo.InvariantCulture, $"{path}.key must be 1 to {MaxKeyLength} letters, digits, '_' or '-'."));
        }

        var file = EncryptedFilePath.Create(entry.File);
        if (file.IsFailure)
        {
            throw Invalid($"{path}.file: {file.ErrorDetails?.Detail}");
        }

        if (file.Value.Format is not { } format)
        {
            throw Invalid($"{path}.file must be a YAML or JSON file.");
        }

        if (entry.MaxAgeDays < 1)
        {
            throw Invalid($"{path}.maxAgeDays must be at least 1.");
        }

        DateOnly? lastChanged = null;
        if (entry.LastChanged is not null)
        {
            lastChanged = DateOnly.TryParseExact(entry.LastChanged, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : throw Invalid($"{path}.lastChanged must be a date written as yyyy-MM-dd.");
        }

        return new RegistryCredential(entry.Key, file.Value, format, entry.MaxAgeDays, lastChanged);
    }

    private static InvalidOperationException Invalid(string message) => new($"{RelativePath}: {message}");
}
