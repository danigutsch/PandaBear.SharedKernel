using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Attaches the same data, templates, certificates and reviewed blueprints to both Authentik roles.</summary>
internal static class AuthentikFiles
{
    /// <summary>Projects storage and exact native configuration for local execution or Compose publication.</summary>
    internal static void Configure(IResourceBuilder<DockerComposeEnvironmentResource> environment, IResourceBuilder<ContainerResource>[] writers,
        AuthentikService service, IReadOnlyDictionary<string, string> snapshots, bool disposable)
    {
        var local = writers[0].ApplicationBuilder.ExecutionContext.IsRunMode;
        MountStorage(writers, service, disposable, local);
        var index = 0;
        foreach (var (file, contents) in snapshots.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{service.Id}-blueprint-{index++}");
            if (!local)
            {
                environment.ConfigureComposeFile(compose => compose.AddConfig(new Config { Name = name, Content = contents.Replace("$", "$$", StringComparison.Ordinal) }));
            }

            foreach (var writer in writers)
            {
                if (local)
                {
                    writer.WithContainerFiles("/blueprints/local", [new ContainerFile { Name = file, Contents = contents }]);
                }
                else
                {
                    writer.PublishAsDockerComposeService((_, node) => node.AddConfig(new ConfigReference { Source = name, Target = "/blueprints/local/" + file }));
                }
            }
        }
    }

    private static void MountStorage(IResourceBuilder<ContainerResource>[] writers, AuthentikService service, bool disposable, bool local)
    {
        var session = disposable && local ? service.Id + "-" + Guid.NewGuid().ToString("N") : null;
        foreach (var directory in new[] { "data", "templates", "certs" })
        {
            var readOnly = directory == "certs";
            var target = "/" + directory;
            var source = service.StorageRoot + target;
            foreach (var writer in writers)
            {
                if (local)
                {
                    if (session is null)
                    {
                        writer.WithBindMount(source, target, isReadOnly: readOnly);
                    }
                    else
                    {
                        writer.WithVolume(session + "-" + directory, target, isReadOnly: readOnly);
                    }
                }
                else
                {
                    writer.PublishAsDockerComposeService((_, node) =>
                    {
                        var volume = SiteComposition.Bind(source, target);
                        volume.ReadOnly = readOnly;
                        node.Volumes.Add(volume);
                    });
                }
            }
        }
    }
}
