using System.Text.Json;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>A temporary application folder with Grafana configuration files, deleted on disposal.</summary>
internal sealed class TemporaryGrafanaApplication : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Gets the application folder, which does not exist until a file is written.</summary>
    public string Root => Path.Combine(_directory.Path, "application");

    /// <summary>Gets a path that never exists, for tests of an application without configuration.</summary>
    public string Absent(string name) => Path.Combine(_directory.Path, "absent", name);

    /// <summary>Writes a file below the application folder, creating its folders.</summary>
    /// <param name="relativePath">The path below the application folder.</param>
    /// <param name="content">The file content.</param>
    /// <returns>The application folder.</returns>
    public string Write(string relativePath, string content)
    {
        var target = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, content);
        return Root;
    }

    /// <summary>Builds a minimal dashboard document.</summary>
    /// <param name="uid">The dashboard UID.</param>
    /// <param name="title">The dashboard title.</param>
    public static string Dashboard(string uid, string title) =>
        JsonSerializer.Serialize(new Dictionary<string, object> { ["uid"] = uid, ["title"] = title, ["panels"] = Array.Empty<object>() });

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
