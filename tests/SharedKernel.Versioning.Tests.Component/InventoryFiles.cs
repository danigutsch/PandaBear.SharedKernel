namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Writes lock files, project assets files, and project files for package inventory tests.</summary>
internal static class InventoryFiles
{
    /// <summary>Writes <c>packages.lock.json</c> in <paramref name="directory"/> (relative to the root) resolving the given <c>id@version</c> pairs.</summary>
    public static async Task WriteLock(string root, string directory, params string[] packages)
    {
        var entries = string.Join(",", packages.Select(package =>
        {
            var (id, version) = Split(package, '@');
            return $"\"{id}\":{{\"type\":\"Transitive\",\"resolved\":\"{version}\"}}";
        }));
        await Write(root, directory + "/packages.lock.json", $"{{\"version\":2,\"dependencies\":{{\"net10.0\":{{{entries}}}}}}}");
    }

    /// <summary>Writes <c>obj/project.assets.json</c> in <paramref name="directory"/> restoring the given <c>id@version</c> pairs, plus a project reference.</summary>
    public static async Task WriteAssets(string root, string directory, params string[] packages)
    {
        await WriteAssetsAt(root, directory + "/obj/project.assets.json", packages);
    }

    /// <summary>Writes a <c>project.assets.json</c> at <paramref name="relativePath"/> restoring the given <c>id@version</c> pairs, plus a project reference.</summary>
    public static async Task WriteAssetsAt(string root, string relativePath, params string[] packages)
    {
        var entries = string.Join(",", packages.Select(package =>
        {
            var (id, version) = Split(package, '@');
            return $"\"{id}/{version}\":{{\"type\":\"package\"}}";
        }).Append("\"Other.Project/1.0.0\":{\"type\":\"project\"}"));
        await Write(root, relativePath, $"{{\"version\":3,\"targets\":{{\"net10.0\":{{{entries}}}}}}}");
    }

    /// <summary>Writes <c>packages.lock.json</c> in <paramref name="directory"/> with one target per entry of <paramref name="targets"/>, each resolving the given <c>id@version</c> pairs.</summary>
    public static async Task WriteLockTargets(string root, string directory, string[] targets, params string[] packages)
    {
        var entries = string.Join(",", packages.Select(package =>
        {
            var (id, version) = Split(package, '@');
            return $"\"{id}\":{{\"type\":\"Transitive\",\"resolved\":\"{version}\"}}";
        }));
        var content = string.Join(",", targets.Select(target => $"\"{target}\":{{{entries}}}"));
        await Write(root, directory + "/packages.lock.json", $"{{\"version\":2,\"dependencies\":{{{content}}}}}");
    }

    /// <summary>Writes an empty project file named after the directory.</summary>
    public static async Task WriteProject(string root, string directory) =>
        await Write(root, directory + "/" + Path.GetFileName(directory) + ".csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");

    /// <summary>Writes a project file named after the directory with the given content.</summary>
    public static async Task WriteProject(string root, string directory, string content) =>
        await Write(root, directory + "/" + Path.GetFileName(directory) + ".csproj", content);

    /// <summary>Writes a project file that opts out of locking, as a lock-exempt project must.</summary>
    public static async Task WriteExemptProject(string root, string directory) =>
        await WriteProject(root, directory, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><RestorePackagesWithLockFile>false</RestorePackagesWithLockFile></PropertyGroup></Project>");

    /// <summary>Writes <c>.config/sharedkernel-repo.json</c> with the lock-exempt projects and the extra properties.</summary>
    public static async Task WriteConfig(string root, string[] exempt, string extra = "") =>
        await Write(root, ".config/sharedkernel-repo.json", $"{{\"version\":1,\"lockExemptProjects\":[{string.Join(",", exempt.Select(project => $"\"{project}\""))}]{extra}}}");

    private static (string Left, string Right) Split(string value, char separator)
    {
        var index = value.AsSpan().LastIndexOf(separator);
        return (value[..index], value[(index + 1)..]);
    }

    private static async Task Write(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
    }
}
