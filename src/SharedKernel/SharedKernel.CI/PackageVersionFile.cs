using System.Xml;
using System.Xml.Linq;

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
