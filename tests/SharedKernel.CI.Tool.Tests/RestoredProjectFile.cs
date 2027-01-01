namespace SharedKernel.CI.Tool.Tests;

/// <summary>Writes a project and the part of its restore that the metrics scan reads.</summary>
internal static class RestoredProjectFile
{
    /// <summary>Writes the project below its own directory.</summary>
    /// <param name="root">The directory of the repository.</param>
    /// <param name="name">The name of the project.</param>
    /// <param name="sdk">The SDK of the project.</param>
    /// <param name="reference">The relative path of a project that it references.</param>
    /// <returns>The path and the target framework of the project.</returns>
    public static (string Project, string Framework) Write(string root, string name, string sdk, string? reference = null)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        Directory.CreateDirectory(Path.Combine(directory, "obj"));
        var project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, $"<Project Sdk=\"{sdk}\" />");
        var libraries = reference is null ? string.Empty : "\"Referenced/1.0.0\":{\"type\":\"project\",\"msbuildProject\":\"" + reference + "\"}";
        File.WriteAllText(Path.Combine(directory, "obj", "project.assets.json"), "{\"libraries\":{" + libraries + "}}");
        return (project, "net11.0");
    }
}
