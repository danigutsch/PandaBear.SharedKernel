using SharedKernel.Testing.Packaging;

namespace SharedKernel.Testing.Tests;

/// <summary>
/// Writes the project file that consumes the packed <c>PandaBear.SharedKernel.GovernedLiterals.Build</c> package.
/// </summary>
internal static class GovernedLiteralsConsumerProject
{
    /// <summary>
    /// Creates the project file for the framework of the running tests.
    /// </summary>
    /// <param name="workspace">The workspace that supplies the package reference.</param>
    /// <param name="properties">Extra MSBuild property elements for the project.</param>
    /// <returns>The project file content.</returns>
    public static string Create(PackageConsumptionWorkspace workspace, string properties) =>
        $$"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
            <Nullable>enable</Nullable>
            {{properties}}
          </PropertyGroup>
          <ItemGroup>
            {{workspace.GetPackageReference("PandaBear.SharedKernel.GovernedLiterals.Build", "PrivateAssets=\"all\"")}}
          </ItemGroup>
        </Project>
        """;
}
