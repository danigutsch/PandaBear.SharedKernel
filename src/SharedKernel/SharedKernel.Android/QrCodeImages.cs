using System.Globalization;
using System.Text;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Android;

/// <summary>Draws the addresses of a list as SVG files in a directory. No message holds an address.</summary>
public sealed class QrCodeImages
{
    /// <summary>The largest list: 64 KiB.</summary>
    public const int MaxBytes = 64 * 1024;

    private const int MaxCodes = 64;
    private const int MaxUrlLength = 2048;
    private const int MaxImageBytes = 1024 * 1024;
    private const int ModuleSize = 6;

    private readonly IReadOnlyList<(string FileName, byte[] Content)> _images;

    private QrCodeImages(IReadOnlyList<(string, byte[])> images) => _images = images;

    /// <summary>Reads a list and draws its codes.</summary>
    /// <param name="content">JSON such as <c>{"version":1,"codes":[{"name":"installer","url":"https://phone.example.invalid/app.apk"}]}</c>.</param>
    /// <exception cref="InvalidOperationException">The list is invalid. The message names the position of a code and no address.</exception>
    public static QrCodeImages Parse(ReadOnlySpan<byte> content)
    {
        QrCodeListDocument? list;
        try
        {
            list = JsonSerializer.Deserialize(content, PhoneJsonContext.Default.QrCodeListDocument);
        }
        catch (JsonException)
        {
            // WHY: The message of the parser can repeat a part of the list.
            throw new InvalidOperationException("The QR code list is not valid JSON of the documented form.");
        }

        if (list is not { Version: 1, Codes.Count: > 0 and <= MaxCodes })
        {
            throw new InvalidOperationException("The QR code list needs version 1 and 1 to 64 codes.");
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        List<(string, byte[])> images = [];
        foreach (var code in list.Codes)
        {
            // WHY: JSON can hold null entries in spite of the type.
            if ((QrCodeListEntry?)code is null || !FileNames.IsSlug(code.Name) || !names.Add(code.Name) || !IsAddress(code.Url))
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Code {images.Count + 1} of the QR code list needs a name of its own with lowercase letters, digits or '-', and an https address of at most 2048 ASCII characters without user information."));
            }

            images.Add(($"qr-{code.Name}.svg", Encoding.UTF8.GetBytes(QrCode.Encode(Encoding.ASCII.GetBytes(code.Url)).ToSvg(ModuleSize))));
        }

        return new QrCodeImages(images);
    }

    /// <summary>Compares the files with the list, and writes the ones that differ when asked. On Unix the files get mode 0600, because an address can grant access.</summary>
    /// <param name="directory">The directory. It is created when needed.</param>
    /// <param name="apply">Whether files are written.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The names of the files that differed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A file or the directory itself is a symbolic link.</exception>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    public async Task<IReadOnlyList<string>> Write(string directory, bool apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var target = OwnerOnly.Resolve(Path.GetFullPath(directory));
        List<string> pending = [];
        foreach (var (name, content) in _images)
        {
            var path = RepositoryPath.Parse(name).ResolveUnder(target);
            if (await IsCurrent(path, content, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            pending.Add(name);
            if (apply)
            {
                OwnerOnly.CreateDirectory(target);
                SecureFile.WriteAllBytes(path, content, overwrite: true, cancellationToken);
            }
        }

        return pending;
    }

    private static async Task<bool> IsCurrent(string path, byte[] content, CancellationToken cancellationToken) =>
        File.Exists(path)
        && (OperatingSystem.IsWindows() || File.GetUnixFileMode(path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite))
        && await BoundedReader.ReadFile(path, MaxImageBytes, cancellationToken).ConfigureAwait(false) is { } existing
        && existing.AsSpan().SequenceEqual(content);

    private static bool IsAddress(string value) =>
        value.Length <= MaxUrlLength
        && value.All(static character => character is > ' ' and < (char)0x7F)
        && Uri.TryCreate(value, UriKind.Absolute, out var address)
        && address.Scheme == Uri.UriSchemeHttps
        && address.UserInfo.Length == 0;
}
