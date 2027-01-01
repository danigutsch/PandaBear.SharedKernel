using System.Xml;
using System.Xml.Linq;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Compares two revisions of a central package version file.</summary>
internal static class PackageVersionFile
{
    /// <summary>The name of the file in which NuGet central package management keeps the versions.</summary>
    public const string FileName = "Directory.Packages.props";

    /// <summary>The name of the lock file that a restore writes beside a project.</summary>
    public const string LockFileName = "packages.lock.json";

    /// <summary>
    /// Reports whether <paramref name="before"/> and <paramref name="after"/> are equal apart from their <c>PackageVersion</c> and
    /// <c>GlobalPackageReference</c> items and their comments. Text that is not XML is never equal.
    /// </summary>
    public static bool DiffersOnlyInPackages(string before, string after)
    {
        try
        {
            return XNode.DeepEquals(WithoutPackages(before), WithoutPackages(after));
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Returns the changed package version files of the repository at <paramref name="root"/> that differ from the revision
    /// <paramref name="show"/> reads only in their package versions. It returns none unless every test project has a lock file.
    /// </summary>
    public static async Task<HashSet<string>> ChangedOnlyInPackages(
        string root, IReadOnlySet<string> tests, IReadOnlyList<string>? changes, Func<string, Task<string>> show)
    {
        // WHY: A locked restore fails unless every lock file that a version change reaches changes with it, so those lock files bound
        // the tests. That holds only while each test project has a lock file.
        var files = new HashSet<string>(StringComparer.Ordinal);
        if (changes is null || !tests.All(test => File.Exists(Path.Combine(root, Path.GetDirectoryName(test) ?? string.Empty, LockFileName))))
        {
            return files;
        }

        foreach (var path in changes.Where(static path => Path.GetFileName(path) == FileName))
        {
            try
            {
                var before = await show(path).ConfigureAwait(false);
                if (DiffersOnlyInPackages(before, await BoundedReader.ReadAllText(Path.Combine(root, path), BoundedReader.TextFileLimit, CancellationToken.None).ConfigureAwait(false)))
                {
                    files.Add(path);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException or UnauthorizedAccessException)
            {
                // WHY: A file without a readable revision on both sides is classified as any other path.
            }
        }

        return files;
    }

    private static XDocument WithoutPackages(string text)
    {
        var document = XDocument.Parse(text);
        document.DescendantNodes()
            .Where(static node => node is XComment or XElement { Name.LocalName: "PackageVersion" or "GlobalPackageReference" })
            .ToArray()
            .Remove();
        return document;
    }
}
