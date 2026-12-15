namespace Aspire.Hosting;

/// <summary>Describes the settings that a project reads its protection material from, and where a local run keeps the generated files.</summary>
public sealed class GeneratedProtectionMaterialOptions
{
    /// <summary>Gets or sets the configuration section of the feature, such as <c>Payments</c>. Required.</summary>
    public string ConfigurationSection { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the subsection of <see cref="ConfigurationSection"/> that holds <c>KeyDirectory</c> and <c>CertificatePath</c>.
    /// </summary>
    public string ProtectionSection { get; set; } = "Protection";

    /// <summary>Gets or sets the folder below the local application data folder that holds all generated material of the application. Required.</summary>
    public string ApplicationDirectoryName { get; set; } = string.Empty;

    /// <summary>Gets or sets the folder of this feature below <see cref="ApplicationDirectoryName"/>. Empty uses the lowercase section name.</summary>
    public string DirectoryName { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject of the self-signed certificate, such as <c>CN=My app local development payments</c>. Required.</summary>
    public string CertificateSubject { get; set; } = string.Empty;

    /// <summary>Gets the settings that the project receives in addition to the enablement and protection settings, keyed by configuration key.</summary>
    public IDictionary<string, string> AdditionalSettings { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The folder of the feature below the application folder.</summary>
    internal string ResolvedDirectoryName => string.IsNullOrWhiteSpace(DirectoryName) ? ConfigurationSection.ToLowerInvariant() : DirectoryName;

    /// <summary>The configuration key that enables the feature.</summary>
    internal string EnabledKey => $"{ConfigurationSection}:Enabled";

    /// <summary>The configuration key of the key ring directory.</summary>
    internal string KeyDirectoryKey => $"{ConfigurationSection}:{ProtectionSection}:KeyDirectory";

    /// <summary>The configuration key of the certificate path.</summary>
    internal string CertificatePathKey => $"{ConfigurationSection}:{ProtectionSection}:CertificatePath";

    /// <summary>The configuration key that moves the generated folder.</summary>
    internal string GeneratedDirectoryKey => $"{ConfigurationSection}:GeneratedDirectory";

    /// <summary>Throws when a required option is missing or out of range.</summary>
    /// <exception cref="ArgumentException">A required option is blank or invalid.</exception>
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ConfigurationSection);
        ArgumentException.ThrowIfNullOrWhiteSpace(ProtectionSection);
        ArgumentException.ThrowIfNullOrWhiteSpace(ApplicationDirectoryName);
        ArgumentException.ThrowIfNullOrWhiteSpace(CertificateSubject);
        foreach (var name in new[] { ApplicationDirectoryName, ResolvedDirectoryName })
        {
            if (name.Contains('/', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal) || name is "." or "..")
            {
                throw new ArgumentException($"'{name}' must be one folder name.", nameof(GeneratedProtectionMaterialOptions));
            }
        }
    }
}
