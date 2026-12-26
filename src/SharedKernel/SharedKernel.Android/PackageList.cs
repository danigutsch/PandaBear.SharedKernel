using System.Globalization;
using System.Text;

namespace SharedKernel.Android;

/// <summary>A reviewed list of Android packages: one name per line, and <c>#</c> starts a comment.</summary>
public sealed class PackageList
{
    /// <summary>The largest list file: 64 KiB.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>The most packages of one list.</summary>
    private const int MaxPackages = 512;
    private const string FrameworkPackage = "android";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private PackageList(IReadOnlyList<(int Line, string Name)> packages) => Packages = packages;

    /// <summary>Gets the packages with their line numbers.</summary>
    internal IReadOnlyList<(int Line, string Name)> Packages { get; }

    /// <summary>Parses the text of a list.</summary>
    /// <param name="content">The UTF-8 text.</param>
    /// <exception cref="InvalidOperationException">The list is empty or too large, or a line is not a package name or repeats one. The message names the line.</exception>
    public static PackageList Parse(ReadOnlySpan<byte> content)
    {
        string text;
        try
        {
            text = content.Length <= MaxBytes ? StrictUtf8.GetString(content) : throw new InvalidOperationException("The package list is larger than 64 KiB.");
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidOperationException("The package list is not UTF-8 text.", exception);
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        List<(int, string)> packages = [];
        var number = 0;
        foreach (var line in text.Split('\n'))
        {
            number++;
            var name = line.Split('#', 2)[0].Trim();
            if (name.Length == 0)
            {
                continue;
            }

            // WHY: The framework itself has a name without a dot, so it would look like a typing error.
            if (name == FrameworkPackage)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Line {number} of the package list names a protected package. Nothing was changed."));
            }

            if (!AndroidNames.IsPackage(name) || !names.Add(name))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Line {number} of the package list is not a package name, or repeats one."));
            }

            packages.Add((number, name));
        }

        return packages.Count is > 0 and <= MaxPackages
            ? new PackageList(packages)
            : throw new InvalidOperationException("The package list needs 1 to 512 packages.");
    }
}
