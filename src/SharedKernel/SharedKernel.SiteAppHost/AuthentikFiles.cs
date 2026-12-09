using System.Text;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker;
using Aspire.Hosting.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.IO;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Attaches the same data, templates, certificates and reviewed blueprints to both Authentik roles.</summary>
internal static class AuthentikFiles
{
    private const UnixFileMode Readable = UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode DirectoryMode = Readable | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>Projects storage and exact native configuration for local execution or Compose publication.</summary>
    internal static void Configure(IResourceBuilder<DockerComposeEnvironmentResource> environment, IResourceBuilder<ContainerResource>[] writers,
        AuthentikService service, IReadOnlyDictionary<string, string> snapshots, bool disposable, string? runDirectory)
    {
        var local = writers[0].ApplicationBuilder.ExecutionContext.IsRunMode;
        MountStorage(writers, service, disposable, local);
        var relative = AuthentikBlueprintFiles.PublishedDirectory(service) + "/blueprints";
        foreach (var writer in writers)
        {
            if (local)
            {
                writer.WithBindMount(RepositoryPath.Parse(relative).ResolveUnder(runDirectory!), "/blueprints/local", isReadOnly: true);
            }

            writer.PublishAsDockerComposeService((_, node) =>
                node.Volumes.Add(new Volume { Name = "/blueprints/local", Type = "bind", Source = "./" + relative, Target = "/blueprints/local", ReadOnly = true }));
        }

        if (local)
        {
            WriteFiles(runDirectory!, relative, snapshots);
            return;
        }

        environment.ApplicationBuilder.Pipeline.AddStep("publish-" + service.Id + "-blueprints", context =>
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            var output = context.Services.GetRequiredService<IPipelineOutputService>().GetOutputDirectory();
            WriteFiles(output, relative, snapshots);
            return Task.CompletedTask;
        }, requiredBy: WellKnownPipelineSteps.Publish);
    }

    private static void WriteFiles(string output, string relative, IReadOnlyDictionary<string, string> snapshots)
    {
        var directory = RepositoryPath.Parse(relative).ResolveUnder(output);
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(directory, DirectoryMode);
        }

        if (Directory.EnumerateFileSystemEntries(directory).Any(path => !snapshots.ContainsKey(Path.GetFileName(path))))
        {
            throw new IOException("The published blueprint directory contains an undeclared file.");
        }

        foreach (var (name, contents) in snapshots)
        {
            var path = RepositoryPath.Parse(relative + "/" + name).ResolveUnder(output);
            AtomicFile.Replace(path, Encoding.UTF8.GetBytes(contents));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, Readable);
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
