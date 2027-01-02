using System.Xml.Linq;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Reads the versions of a <c>Directory.Packages.props</c>.</summary>
internal static class CentralPackageVersions
{
    /// <summary>Returns the version of each package, the first one where a package has several with conditions.</summary>
    public static IReadOnlyDictionary<string, string> Read(string path) =>
        XDocument.Load(path).Descendants("PackageVersion").DistinctBy(static item => item.Attribute("Include")!.Value)
            .ToDictionary(static item => item.Attribute("Include")!.Value, static item => item.Attribute("Version")!.Value, StringComparer.Ordinal);
}
