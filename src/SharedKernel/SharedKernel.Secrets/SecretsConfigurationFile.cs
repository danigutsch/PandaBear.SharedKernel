using System.Globalization;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;
using SharedKernel.Packages;

namespace SharedKernel.Secrets;

/// <summary>
/// Reads and validates <c>.config/sharedkernel-secrets.json</c> into a <see cref="SopsCreationRuleSet"/>. The file is strict
/// JSON with <c>"version": 1</c>; errors name the file and the JSON path of the problem and never repeat a value.
/// </summary>
public static class SecretsConfigurationFile
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-secrets.json";

    /// <summary>Reads the configuration under <paramref name="root"/> without following symbolic links.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The creation rules in the order they are tried.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, larger than 1 MiB, not valid version 1, or a rule is invalid.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    public static async Task<SopsCreationRuleSet> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var configuration = await JsonConfigurationFile
            .Read(root, RelativePath, SecretsConfigurationJsonContext.Default.SecretsConfiguration, cancellationToken)
            .ConfigureAwait(false);
        return Validate(configuration);
    }

    /// <summary>
    /// Reads the configuration like <see cref="Read"/> from a file whose rules decide who can read a secret. Only the running account or root may
    /// be able to change the file or a directory above it, up to the root of the file system. Above <paramref name="root"/> a sticky directory,
    /// such as <c>/tmp</c>, is accepted when the running account owns <paramref name="root"/>. On Windows the
    /// administrators and the system count as root, and the directories above <paramref name="root"/> are not checked.
    /// </summary>
    /// <param name="root">The absolute repository root. Except on Windows, its path must not lead through a symbolic link.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The creation rules in the order they are tried.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another account can change the file or a directory above it, a symbolic link is on the path, or the file is missing, larger than 1 MiB, or
    /// not a valid configuration of version 1.
    /// </exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<SopsCreationRuleSet> ReadTrusted(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Parse(await RepositoryFile.ReadConfiguration(root, RelativePath, $"{RelativePath} decides who can read a secret", checksWindows: true, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Returns null for an age-only repository without a policy; a present policy must be valid.</summary>
    /// <exception cref="InvalidOperationException">The policy is linked, invalid or exceeds the size limit.</exception>
    internal static async Task<SopsCreationRuleSet?> ReadOptional(string root, CancellationToken cancellationToken)
    {
        string absolute = RepositoryPath.Parse(RelativePath).ResolveUnder(root);
        try
        {
            _ = File.GetAttributes(absolute);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        // WHY: A present but invalid or special policy file cannot grant an unruled age move.
        using var parent = MoveDirectory.Open(root, RelativePath);
        string name = Path.GetFileName(RelativePath);
        parent.RequireSpelling(name);
        using var file = parent.OpenFile(name);
        var bytes = await BoundedReader.ReadToEnd(file, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw Invalid("The file is larger than 1 MiB.");
        return Parse(bytes);
    }

    /// <summary>Parses and validates a captured repository policy using the normal configuration contract.</summary>
    internal static SopsCreationRuleSet Parse(ReadOnlySpan<byte> content) =>
        Validate(JsonConfigurationFile.Parse(content, RelativePath, SecretsConfigurationJsonContext.Default.SecretsConfiguration));

    private static SopsCreationRuleSet Validate(SecretsConfiguration configuration)
    {
        if (configuration.Version != 1)
        {
            throw Invalid("$.version must be 1.");
        }
        List<SopsCreationRule> rules = [];
        for (var index = 0; index < configuration.CreationRules.Length; index++)
        {
            rules.Add(ParseRule(index, configuration.CreationRules[index]));
        }

        var result = SopsCreationRuleSet.Create(rules);
        return result.IsSuccess ? result.Value : throw Invalid("$.creationRules is invalid.");
    }

    private static SopsCreationRule ParseRule(int index, CreationRuleConfiguration? entry)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"$.creationRules[{index}]");

        // WHY: RespectNullableAnnotations does not cover array elements.
        if (entry?.Recipients is null || entry.PathRegex is null)
        {
            throw Invalid($"{path} must be an object with pathRegex, recipients, and minimumRecipients.");
        }

        List<AgeRecipient> recipients = [];
        for (var position = 0; position < entry.Recipients.Length; position++)
        {
            var recipient = AgeRecipient.Create(entry.Recipients[position]);
            if (recipient.IsFailure)
            {
                throw Invalid(string.Create(CultureInfo.InvariantCulture, $"{path}.recipients[{position}]: {recipient.ErrorDetails?.Detail}"));
            }

            recipients.Add(recipient.Value);
        }

        var set = AgeRecipientSet.Create(recipients);
        if (set.IsFailure)
        {
            throw Invalid($"{path}.recipients: {set.ErrorDetails?.Detail}");
        }

        var rule = SopsCreationRule.Create(entry.PathRegex, set.Value, entry.MinimumRecipients);
        return rule.IsSuccess
            ? rule.Value
            : throw Invalid($"{path}.{rule.ErrorDetails?.ValidationErrors?.Keys.FirstOrDefault() ?? "pathRegex"}: {rule.ErrorDetails?.Detail}");
    }

    private static InvalidOperationException Invalid(string message) => new($"{RelativePath}: {message}");
}
