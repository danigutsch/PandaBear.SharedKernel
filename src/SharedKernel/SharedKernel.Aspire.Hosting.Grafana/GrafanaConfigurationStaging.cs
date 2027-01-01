using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace Aspire.Hosting;

/// <summary>
/// Combines the configuration that ships with the package with the configuration of the application into one
/// folder that a container mounts.
/// </summary>
/// <remarks>
/// A file of the application replaces the shipped file with the same relative path. A dashboard of the application
/// also replaces the shipped dashboard with the same UID, whatever its file name.
/// </remarks>
internal static class GrafanaConfigurationStaging
{
    private const string DashboardsFolder = "dashboards";
    private const string DefaultsPrefix = "Defaults/";
    private const string StagingFolder = "sharedkernel-grafana";
    private const string JsonExtension = ".json";

    /// <summary>Stages a folder that holds the shipped defaults under <paramref name="defaultsFolder"/> and the application files.</summary>
    /// <param name="defaultsFolder">The folder of the shipped defaults, for example <c>loki</c>.</param>
    /// <param name="applicationFolder">The application folder that overlays the defaults; it need not exist.</param>
    /// <param name="includeDashboards">Whether the shipped dashboards are added under <c>dashboards</c>.</param>
    /// <returns>The staged folder.</returns>
    public static string Stage(string defaultsFolder, string applicationFolder, bool includeDashboards)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var prefix = $"{DefaultsPrefix}{defaultsFolder}/";
        foreach (var name in GrafanaDashboardCatalog.ResourceNames(prefix))
        {
            files[name[prefix.Length..]] = ReadResource(name);
        }

        if (includeDashboards)
        {
            foreach (var descriptor in GrafanaDashboardCatalog.Dashboards)
            {
                files[$"{DashboardsFolder}/{descriptor.Uid}{JsonExtension}"] = Encoding.UTF8.GetBytes(GrafanaDashboardCatalog.ReadJson(descriptor.Uid));
            }
        }

        Overlay(files, applicationFolder);
        return Write(files, applicationFolder, defaultsFolder);
    }

    private static void Overlay(Dictionary<string, byte[]> files, string applicationFolder)
    {
        if (!Directory.Exists(applicationFolder))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(applicationFolder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(applicationFolder, path).Replace('\\', '/');
            var content = BoundedReader.ReadAllBytes(path, BoundedReader.ReportFileLimit);
            if (IsDashboard(relative))
            {
                RemoveShippedDashboard(files, relative, content);
            }

            files[relative] = content;
        }
    }

    private static bool IsDashboard(string relative) =>
        relative.StartsWith($"{DashboardsFolder}/", StringComparison.Ordinal)
        && relative.EndsWith(JsonExtension, StringComparison.OrdinalIgnoreCase);

    private static void RemoveShippedDashboard(Dictionary<string, byte[]> files, string relative, byte[] content)
    {
        var uid = GrafanaDashboardCatalog.ReadUid(Encoding.UTF8.GetString(content));
        var shipped = GrafanaDashboardCatalog.Dashboards.Any(dashboard => string.Equals(dashboard.Uid, uid, StringComparison.Ordinal));
        var shippedPath = $"{DashboardsFolder}/{uid}{JsonExtension}";
        if (shipped)
        {
            files.Remove(shippedPath);
        }

        if (!string.Equals(relative, shippedPath, StringComparison.Ordinal)
            && GrafanaDashboardCatalog.Dashboards.Any(dashboard => string.Equals($"{DashboardsFolder}/{dashboard.Uid}{JsonExtension}", relative, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"The dashboard file '{relative}' has the UID '{uid}' but its name belongs to a shipped dashboard with another UID; name the file after its UID.");
        }
    }

    private static string Write(Dictionary<string, byte[]> files, string applicationFolder, string defaultsFolder)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(applicationFolder))))[..16];
        var root = Path.Combine(Path.GetTempPath(), StagingFolder, defaultsFolder, key);
        foreach (var (relative, content) in files)
        {
            var target = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target) || !BoundedReader.ReadAllBytes(target, BoundedReader.ReportFileLimit).AsSpan().SequenceEqual(content))
            {
                File.WriteAllBytes(target, content);
            }
        }

        // WHY: Keep the folder itself so a running container keeps its mount; only drop files that are no longer wanted.
        foreach (var existing in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            if (!files.ContainsKey(Path.GetRelativePath(root, existing).Replace('\\', '/')))
            {
                File.Delete(existing);
            }
        }

        return root;
    }

    private static byte[] ReadResource(string name)
    {
        using var stream = GrafanaDashboardCatalog.OpenResource(name);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
