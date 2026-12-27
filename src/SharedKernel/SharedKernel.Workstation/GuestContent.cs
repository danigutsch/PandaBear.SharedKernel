using System.Runtime.Versioning;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>What the files of the repository say about the guest.</summary>
/// <param name="Domains">The domains that the guest can reach.</param>
/// <param name="CloudInit">The template of the cloud-init data.</param>
/// <param name="Includes">The files that the template includes, in the order of the declaration.</param>
internal sealed record GuestContent(IReadOnlyList<string> Domains, ReadOnlyMemory<byte> CloudInit, IReadOnlyList<ReadOnlyMemory<byte>> Includes)
{
    /// <summary>The largest cloud-init data in bytes. It is one argument of a program, and Linux allows 128 KiB for one.</summary>
    public const int MaxCloudInit = 64 * 1024;

    private static readonly GuestNetwork SampleNetwork = new("192.0.2.1", "192.0.2.10", "192.0.2.0/24");

    /// <summary>
    /// Reads the files. Only the running account or root can be able to change them, and each included file must have its declared SHA-256. It also
    /// fills in the template once, so that a template that does not work stops a run before the first change.
    /// </summary>
    /// <param name="root">The absolute root of the repository, without links in its path.</param>
    /// <param name="declaration">The guest.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">A file is not what the declaration says, or another account can change it.</exception>
    /// <exception cref="IOException">A file is a link or cannot be read.</exception>
    [SupportedOSPlatform("linux")]
    public static async Task<GuestContent> Read(string root, GuestVmDeclaration declaration, CancellationToken cancellationToken)
    {
        List<string> domains = [.. declaration.Proxy.AllowedDomains];
        foreach (var file in declaration.Proxy.DomainFiles)
        {
            domains.AddRange(ReadDomains(file, await ReadSource(root, file.File, cancellationToken).ConfigureAwait(false)));
        }

        if (domains.Count == 0)
        {
            throw new InvalidOperationException("The files in guestVm.proxy.domainFiles name no domain, so the guest could reach nothing.");
        }

        List<ReadOnlyMemory<byte>> includes = [];
        foreach (var include in declaration.Guest.Includes)
        {
            var source = await ReadSource(root, include.Source, cancellationToken).ConfigureAwait(false);
            includes.Add(AuthorizedKeysText.Digest(source.Span) == include.Sha256
                ? source
                : throw new InvalidOperationException($"{include.Source} does not have the SHA-256 that guestVm.guest.includes declares."));
        }

        GuestContent content = new(
            [.. domains.Distinct(StringComparer.Ordinal)],
            await ReadSource(root, declaration.Guest.CloudInit, cancellationToken).ConfigureAwait(false),
            includes);
        _ = content.Render(declaration, SampleNetwork, "ssh-ed25519 AAAA");
        return content;
    }

    /// <summary>Returns the cloud-init data.</summary>
    /// <param name="declaration">The guest.</param>
    /// <param name="network">The addresses.</param>
    /// <param name="publicKey">The public key of the host.</param>
    /// <exception cref="InvalidOperationException">The template uses a variable that nobody declares, or the data is too large or no cloud-init data.</exception>
    public string Render(GuestVmDeclaration declaration, GuestNetwork network, string publicKey)
    {
        var variables = GuestVariables.Values(declaration, Domains, network, publicKey);
        Dictionary<string, string> all = new(variables, StringComparer.Ordinal);
        for (var index = 0; index < Includes.Count; index++)
        {
            var include = declaration.Guest.Includes[index];
            var text = Named(include.Source, () => TemplateText.Decode(include.IsTemplate ? TemplateText.Render(Includes[index].Span, variables) : Includes[index].Span));
            all[include.Variable] = Indented(text, include.Indent);
        }

        var data = Named(declaration.Guest.CloudInit, () => TemplateText.Render(CloudInit.Span, all));
        if (data.Length > MaxCloudInit)
        {
            throw new InvalidOperationException($"The cloud-init data of the guest is larger than {MaxCloudInit / 1024} KiB.");
        }

        var rendered = TemplateText.Decode(data);
        return rendered.StartsWith("#cloud-config\n", StringComparison.Ordinal)
            ? rendered
            : throw new InvalidOperationException($"{declaration.Guest.CloudInit} must start with the line #cloud-config.");
    }

    private static T Named<T>(string source, Func<T> render)
    {
        try
        {
            return render();
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{source}: {exception.Message}", exception);
        }
    }

    private static string Indented(string text, int indent) => string.Join(
        '\n', text.TrimEnd().Split('\n').Select(line => line.TrimEnd('\r') is { Length: > 0 } content ? new string(' ', indent) + content : string.Empty));

    [SupportedOSPlatform("linux")]
    private static async Task<ReadOnlyMemory<byte>> ReadSource(string root, string file, CancellationToken cancellationToken) =>
        await TrustedSource.Read(root, RepositoryPath.Parse(file), cancellationToken).ConfigureAwait(false);

    private static string[] ReadDomains(GuestDomainFile file, ReadOnlyMemory<byte> content)
    {
        string[] domains;
        try
        {
            using var document = JsonDocument.Parse(content);
            domains = [.. document.RootElement.GetProperty(file.Member).EnumerateArray().Select(static item => item.GetString() ?? string.Empty)];
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{file.File} must be a JSON object whose property {file.Member} is a list of domain names.", exception);
        }

        return Array.Find(domains, static domain => !GuestForm.IsDomain(domain)) is { } other
            ? throw new InvalidOperationException($"{file.File}: '{UntrustedText.Shown(other)}' in {file.Member} is not a domain name, optionally with *. before it.")
            : domains;
    }
}
