using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Gives a project the key ring directory and encryption certificate that a feature needs, generated for a local run.</summary>
public static class GeneratedProtectionMaterialExtensions
{
    private const string KeyRingDirectoryName = "keys";
    private const string CertificateFileName = "protection.pfx";
    private const int CertificateYears = 10;
    private const int RenewalWindowDays = 30;

    /// <summary>
    /// Enables a feature of the project in run mode with a generated, reusable key ring directory and self-signed certificate, which
    /// live only in the local application data folder.
    /// </summary>
    /// <typeparam name="T">The resource type.</typeparam>
    /// <param name="builder">The project resource.</param>
    /// <param name="configure">Describes the configuration section and the generated folder and certificate.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A required option is blank or a folder name is not one folder.</exception>
    /// <remarks>
    /// <para>
    /// The project receives <c>{section}:Enabled</c> as <c>true</c>, the key directory and certificate path, and the additional settings.
    /// The call does nothing in a publish, which provides its own material, and when the AppHost configuration already has the enablement
    /// or either protection setting, so an existing setup is never overridden or orphaned. <c>{section}:GeneratedDirectory</c> moves the
    /// generated folder.
    /// </para>
    /// <para>
    /// A key ring is readable only with the certificate that protected it. A certificate that is missing, unreadable, without its private
    /// key or within 30 days of expiry is replaced, and the existing key directory is moved to a <c>.bak-</c> sibling, never deleted. The
    /// certificate has no password; the files are created owner-only on Unix.
    /// </para>
    /// </remarks>
    public static IResourceBuilder<T> WithGeneratedProtectionMaterial<T>(
        this IResourceBuilder<T> builder,
        Action<GeneratedProtectionMaterialOptions> configure)
        where T : IResourceWithEnvironment
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new GeneratedProtectionMaterialOptions();
        configure(options);
        options.Validate();

        var configuration = builder.ApplicationBuilder.Configuration;
        if (!builder.ApplicationBuilder.ExecutionContext.IsRunMode
            || new[] { options.EnabledKey, options.KeyDirectoryKey, options.CertificatePathKey }
                .Any(key => !string.IsNullOrWhiteSpace(configuration[key])))
        {
            return builder;
        }

        var configured = configuration[options.GeneratedDirectoryKey];
        var root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), options.ApplicationDirectoryName, options.ResolvedDirectoryName)
            : configured);
        var keyDirectory = Path.Combine(root, KeyRingDirectoryName);
        var certificatePath = Path.Combine(root, CertificateFileName);
        EnsureProtectionMaterial(root, keyDirectory, certificatePath, options.CertificateSubject);

        builder.WithEnvironment(EnvironmentName(options.EnabledKey), "true")
            .WithEnvironment(EnvironmentName(options.KeyDirectoryKey), keyDirectory)
            .WithEnvironment(EnvironmentName(options.CertificatePathKey), certificatePath);
        foreach (var (key, value) in options.AdditionalSettings)
        {
            builder.WithEnvironment(EnvironmentName(key), value);
        }

        return builder;
    }

    private static string EnvironmentName(string configurationKey) => configurationKey.Replace(":", "__", StringComparison.Ordinal);

    private static void EnsureProtectionMaterial(string root, string keyDirectory, string certificatePath, string subject)
    {
        CreatePrivateDirectory(root);
        if (!HasUsableCertificate(certificatePath))
        {
            // WHY: A key ring is only readable with the certificate that protected it, so a replaced certificate
            // orphans its keys. They are moved aside rather than deleted so nothing is lost irreversibly.
            if (Directory.Exists(keyDirectory))
            {
                Directory.Move(keyDirectory, $"{keyDirectory}.bak-{TimeProvider.System.GetUtcNow():yyyyMMddHHmmssfff}");
            }

            WriteCertificate(certificatePath, subject);
        }

        CreatePrivateDirectory(keyDirectory);
    }

    private static bool HasUsableCertificate(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, null, X509KeyStorageFlags.EphemeralKeySet);
            var renewAfter = TimeProvider.System.GetUtcNow().AddDays(RenewalWindowDays).UtcDateTime;
            return certificate.HasPrivateKey && certificate.NotAfter.ToUniversalTime() > renewAfter;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static void WriteCertificate(string path, string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var now = TimeProvider.System.GetUtcNow();
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(CertificateYears));
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        // WHY: Written to a new file and moved into place, so a concurrent AppHost or an interrupted write never
        // exposes a partial certificate, and the final file always gets the owner-only mode of a new file.
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        using (var stream = new FileStream(temporaryPath, options))
        {
            stream.Write(certificate.Export(X509ContentType.Pfx));
        }

        File.Move(temporaryPath, path, overwrite: true);
    }

    private static void CreatePrivateDirectory(string path)
    {
        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsWindows())
        {
            // WHY: Also tightens a directory that already existed with broader permissions.
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
