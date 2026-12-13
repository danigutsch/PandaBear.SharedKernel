namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Locates a project of this repository, because Aspire reads the project file when a resource is added. The tests never start it.</summary>
internal static class StartupProject
{
    /// <summary>Gets the full path of the project file.</summary>
    public static string Path { get; } = System.IO.Path.Combine(
        RepositoryRoot.Locate("SharedKernel.slnx"), "tests", "SharedKernel.TestServices.Host", "SharedKernel.TestServices.Host.csproj");
}
