using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Reads the configuration that a gateway would start with.</summary>
internal static class LiteLlmConfiguration
{
    /// <summary>Returns the text of the configuration file and the arguments that name it.</summary>
    internal static async Task<(string Text, string[] Arguments)> Read(LiteLlmResource resource)
    {
        var files = resource.Annotations.OfType<ContainerFileSystemCallbackAnnotation>().ShouldHaveSingleItem();
        await using var services = new ServiceCollection().BuildServiceProvider();
        var items = await files.Callback(new ContainerFileSystemCallbackContext { Model = resource, Services = services }, TestContext.Current.CancellationToken);
        var file = items.ShouldHaveSingleItem().ShouldBeOfType<ContainerFile>();
        file.Name.ShouldBe("config.json");
        files.DestinationPath.ShouldBe("/etc/litellm");
        return (file.Contents.ShouldNotBeNull(), await ResourceVariables.Arguments(resource));
    }
}
