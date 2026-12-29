namespace SharedKernel.Repositories;

/// <summary>
/// The profiles for test projects: a <c>.props</c> file of the folder that an entry file imports, which selects the
/// Microsoft.Testing.Platform runner and links the shared <c>testconfig.json</c> beside the entry file into every test
/// project, and that <c>testconfig.json</c> with the coverage filters.
/// </summary>
internal static class BaselineTestProfiles
{
    /// <summary>The profile of the MSBuild settings of test projects.</summary>
    public const string PropsProfile = "test-props";

    /// <summary>The profile of the configuration file of test applications.</summary>
    public const string ConfigurationProfile = "test-config";

    /// <summary>
    /// The MSBuild settings. They hold no package reference, because its version and its form are a repository's own.
    /// </summary>
    public const string Props = $"""
        <Project>
          <PropertyGroup>
            <UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
          </PropertyGroup>
          <ItemGroup Condition="'$(MSBuildProjectExtension)' == '.csproj'">
            <Content Include="$(MSBuildThisFileDirectory)../{BaselineMarker.TestConfigurationName}" Link="{BaselineMarker.TestConfigurationName}" CopyToOutputDirectory="PreserveNewest" />
          </ItemGroup>
        </Project>
        """;

    /// <summary>
    /// The configuration of test applications. It has no <c>include</c> filter, because the assemblies to cover are a
    /// repository's own; <c>excludeAssembliesWithoutSources</c> leaves out the assemblies of packages instead.
    /// </summary>
    public const string Configuration = """
        {
          "platformOptions": {
            "Coverlet": {
              "exclude": "[*Tests]*,[*.Tests.*]*",
              "excludeByFile": "**/Migrations/**,**/obj/**,**/*.g.cs,**/*.generated.cs",
              "excludeByAttribute": "ExcludeFromCodeCoverageAttribute,GeneratedCodeAttribute",
              "excludeAssembliesWithoutSources": "MissingAll",
              "format": "cobertura",
              "includeTestAssembly": false
            }
          }
        }
        """;

    /// <summary>
    /// Describes why <paramref name="path"/> cannot hold the profile named <paramref name="profile"/>, or returns
    /// <see langword="null"/> when it can or the profile is another one.
    /// </summary>
    public static string? FindPathError(string? profile, string path)
    {
        var segments = path.Split('/');
        return profile switch
        {
            PropsProfile when segments.Length < 2
                || segments[^2] != BaselineMsBuildFolder.FolderName
                || Path.GetExtension(path) != Path.GetExtension(BaselineMsBuildFolder.PropsName) =>
                $"must name a .props file directly in a folder called {BaselineMsBuildFolder.FolderName} for the profile {profile}, because the entry file beside that folder imports it.",
            ConfigurationProfile when segments[^1] != BaselineMarker.TestConfigurationName =>
                $"must name a file called {BaselineMarker.TestConfigurationName} for the profile {profile}, because the profile {PropsProfile} links that name.",
            _ => null,
        };
    }
}
