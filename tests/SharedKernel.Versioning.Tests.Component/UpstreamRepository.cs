using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Writes the files of a repository that takes a package from the candidate of another repository.</summary>
internal static class UpstreamRepository
{
    /// <summary>Returns the path of the pin.</summary>
    public static string PinPath(string root) => Path.Combine(root, ".config", "sharedkernel-candidate.json");

    /// <summary>Writes the package, its pin and the NuGet configuration, and returns the directory of the feed.</summary>
    public static string Write(string root, string packageId, string version)
    {
        var feed = Path.Combine(root, "feed");
        var package = NuGetPackageBuilder.WritePackage(feed, packageId, version);
        Directory.CreateDirectory(Path.Combine(root, ".config"));
        var pin = new JsonObject
        {
            ["packageVersion"] = version,
            ["packageSha256"] = new JsonObject { [Path.GetFileName(package)] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(package))) },
        };
        File.WriteAllText(PinPath(root), pin.ToJsonString());
        File.WriteAllText(
            Path.Combine(root, "NuGet.Config"),
            """
            <configuration>
              <packageSources>
                <clear />
                <add key="nuget.org" value="https://example.test/v3/index.json" />
                <add key="local" value="feed" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="nuget.org"><package pattern="*" /></packageSource>
                <packageSource key="local"><package pattern="PandaBear.SharedKernel.*" /></packageSource>
              </packageSourceMapping>
            </configuration>
            """);
        return feed;
    }
}
