using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.IntegrationTesting;

/// <summary>Turns off the configuration file watchers of the .NET programs in a test application model.</summary>
internal static class ConfigurationWatchers
{
    private const string ReloadConfigOnChangeVariable = "DOTNET_hostBuilder__reloadConfigOnChange";

    /// <summary>
    /// Sets <c>DOTNET_hostBuilder__reloadConfigOnChange=false</c> on every .NET program resource of <paramref name="model"/>, whether it was
    /// added with <c>AddProject</c> or <c>AddDotnetProject</c>.
    /// </summary>
    public static void TurnOff(IDistributedApplicationBuilder builder, DistributedApplicationModel model)
    {
        foreach (var program in model.Resources.OfType<IResourceWithEnvironment>().Where(static resource => resource is IDotnetProgramResource))
        {
            builder.CreateResourceBuilder(program).WithEnvironment(ReloadConfigOnChangeVariable, "false");
        }
    }
}
