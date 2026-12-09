using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Keeps the local mutable index separate from the verified library, ingest and export paths.</summary>
internal static class PaperlessStorage
{
    private const string Marker = "/run/paperless-library";
    private const string Guard = "test -f /run/paperless-library; actual=$(sha256sum /run/paperless-library); test \"${actual%% *}\" = \"$1\"; exec /init";

    /// <summary>Attaches declared storage and verifies its library identity before application initialization.</summary>
    internal static void Attach(IResourceBuilder<ContainerResource> web, PaperlessService site, bool disposable)
    {
        if (disposable)
        {
            return;
        }

        var publish = web.ApplicationBuilder.ExecutionContext.IsPublishMode;
        web.WithEntrypoint("/bin/sh").WithArgs("-eu", "-c", publish ? Guard.Replace("$", "$$", StringComparison.Ordinal) : Guard, "library-guard", site.Library.MarkerSha256);
        var paths = new (string Source, string Target, bool ReadOnly)[]
        {
            (site.StorageRoot + "/data", "/usr/src/paperless/data", false),
            (site.Library.Root + "/media", "/usr/src/paperless/media", false),
            (site.Library.Root + "/consume", "/usr/src/paperless/consume", false),
            (site.Library.Root + "/export", "/usr/src/paperless/export", false),
            (site.Library.Root + "/.paperless-library", Marker, true)
        };
        foreach (var (source, target, readOnly) in paths)
        {
            if (publish)
            {
                web.PublishAsDockerComposeService((_, node) =>
                {
                    var bind = SiteComposition.Bind(source, target);
                    bind.ReadOnly = readOnly;
                    node.Volumes.Add(bind);
                });
            }
            else
            {
                web.WithBindMount(source, target, readOnly);
            }
        }
    }
}
