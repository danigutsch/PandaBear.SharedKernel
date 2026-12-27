using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Android;

/// <summary>
/// The consumer policy in <c>.config/sharedkernel-android.json</c>. The file and each section are optional; the defaults are the public facts of the
/// Obtainium app. Errors name the file and the JSON path of the problem and never repeat a value.
/// </summary>
public sealed class PhoneConfiguration
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-android.json";

    private readonly PhoneDocument _document;

    private PhoneConfiguration(PhoneDocument document) => _document = document;

    /// <summary>Gets where a phone may be reached.</summary>
    public AdbSettings Adb => _document.Adb ?? new AdbSettings();

    /// <summary>Gets the packages that are never removed or disabled.</summary>
    public PackageSettings Packages => _document.Packages ?? new PackageSettings();

    /// <summary>Gets the settings of the Obtainium app.</summary>
    public ObtainiumSettings Obtainium => _document.Obtainium ?? new ObtainiumSettings();

    /// <summary>Gets the settings of the release check.</summary>
    public ReleaseSettings Releases => _document.Releases ?? new ReleaseSettings();

    /// <summary>Gets the app exports to capture.</summary>
    public IReadOnlyList<CaptureSettings> Captures => _document.Captures ?? [];

    /// <summary>Reads and validates the configuration under <paramref name="root"/> without following symbolic links.</summary>
    /// <param name="root">The repository root directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The configuration, with the defaults when the file does not exist.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is a symbolic link, larger than 1 MiB, or not a valid configuration of version 1.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<PhoneConfiguration> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var document = await JsonConfigurationFile.ReadOptional(root, RelativePath, PhoneJsonContext.Default.PhoneDocument, cancellationToken).ConfigureAwait(false)
            ?? new PhoneDocument(Version: 1);
        return document.Problem is { } problem ? throw new InvalidOperationException($"{RelativePath}: $.{problem}") : new PhoneConfiguration(document);
    }

    /// <summary>Returns the capture with this name.</summary>
    /// <param name="name">The name in the configuration.</param>
    /// <exception cref="InvalidOperationException">The configuration has no such capture.</exception>
    public CaptureSettings GetCapture(string name) =>
        Captures.FirstOrDefault(capture => capture.Name == name) ?? throw new InvalidOperationException($"{RelativePath} declares no capture with this name.");
}
