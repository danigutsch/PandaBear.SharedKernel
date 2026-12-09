using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the generated file of each generator from a validated declaration. Every input is read and every rule checked before any file is returned for writing.</summary>
internal static class GeneratorJobs
{
    /// <summary>Builds the calendar and contacts profile of one person.</summary>
    /// <exception cref="FormatException">The declaration lacks a section, or the person is not declared in the group.</exception>
    /// <exception cref="IOException">An input file cannot be read.</exception>
    internal static async Task<GeneratedFile> Dav(GeneratorSite site, string username, CancellationToken ct)
    {
        var dav = site.Dav ?? throw Missing("dav");
        var person = GeneratorPeople.Named(site.People, dav.Group, username);
        var domain = await Domain(site, ct).ConfigureAwait(false);
        return new($"{dav.OutputDirectory}/{person.Username}.mobileconfig", DavProfileRenderer.Render(dav, person, domain), Private: true);
    }

    /// <summary>Builds the bookmark-sync account import of one person.</summary>
    /// <exception cref="FormatException">The declaration lacks a section, or the person is not declared in the group.</exception>
    /// <exception cref="IOException">An input file cannot be read.</exception>
    internal static async Task<GeneratedFile> Bookmarks(GeneratorSite site, string username, CancellationToken ct)
    {
        var bookmarks = site.Bookmarks ?? throw Missing("bookmarks");
        var person = GeneratorPeople.Named(site.People, bookmarks.Group, username);
        var domain = await Domain(site, ct).ConfigureAwait(false);
        return new($"{bookmarks.OutputDirectory}/{person.Username}.floccus.export.json", Utf8(BookmarkProfileRenderer.Render(bookmarks, person, domain)), Private: true);
    }

    /// <summary>Builds the portal page.</summary>
    /// <exception cref="FormatException">The declaration lacks a section or the catalog is invalid.</exception>
    /// <exception cref="IOException">An input file cannot be read.</exception>
    internal static async Task<GeneratedFile> Portal(GeneratorSite site, CancellationToken ct)
    {
        var portal = site.Portal ?? throw Missing("portal");
        var domain = await Domain(site, ct).ConfigureAwait(false);
        var catalog = await PortalCatalog.Read(site.Directory, portal.Catalog, ct).ConfigureAwait(false);
        return new(portal.Output, Utf8(PortalPageRenderer.Render(portal, catalog, domain)), Private: false);
    }

    /// <summary>Builds the client matrix page.</summary>
    /// <exception cref="FormatException">The declaration lacks a section or the catalog breaks a rule.</exception>
    /// <exception cref="IOException">An input file cannot be read.</exception>
    internal static async Task<GeneratedFile> Clients(GeneratorSite site, CancellationToken ct)
    {
        var clients = site.Clients ?? throw Missing("clients");
        var catalog = await ClientCatalog.Read(site.Directory, clients, ct).ConfigureAwait(false);
        var placement = await ClientPlacement.Read(site.Directory, clients, ct).ConfigureAwait(false);
        var portal = clients.PortalCatalog is { } reference ? await PortalCatalog.Read(site.Directory, reference, ct).ConfigureAwait(false) : null;
        ClientCatalogRules.Check(catalog, placement, portal, clients.FamilyGroup);
        return new(clients.Output, Utf8(ClientMatrixRenderer.Render(clients, catalog, placement)), Private: false);
    }

    /// <summary>Builds the machine-readable interface.</summary>
    /// <exception cref="FormatException">The declaration lacks a section or an input is invalid.</exception>
    /// <exception cref="IOException">An input file cannot be read.</exception>
    internal static async Task<GeneratedFile> Interface(GeneratorSite site, CancellationToken ct)
    {
        var declaration = site.Interface ?? throw Missing("interface");
        var domain = await Domain(site, ct).ConfigureAwait(false);
        var portal = await PortalCatalog.Read(site.Directory, declaration.PortalCatalog, ct).ConfigureAwait(false);
        var catalog = await InterfaceCatalog.Read(site.Directory, declaration, ct).ConfigureAwait(false);
        return new(declaration.Output, Utf8(InterfaceRenderer.Render(declaration, catalog, portal, domain)), Private: false);
    }

    private static async Task<string> Domain(GeneratorSite site, CancellationToken ct)
        => await (site.Domain ?? throw Missing("domain")).Resolve(site.Directory, ct).ConfigureAwait(false);

    private static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);

    private static FormatException Missing(string section) => new($"The declaration has no {section} section, so nothing is generated.");
}
