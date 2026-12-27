using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>Runs the client of Incus as root, and reads what exists from the REST API and never from the wording of an error.</summary>
/// <param name="programs">Runs the programs.</param>
internal sealed class IncusClient(GuestPrograms programs)
{
    /// <summary>The client.</summary>
    public const string Program = "/usr/bin/incus";

    /// <summary>Runs a command that changes something.</summary>
    /// <param name="action">What the command does, for the message of a failure.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="cancellationToken">Cancels the run before it starts.</param>
    public async Task Run(string action, string[] arguments, CancellationToken cancellationToken) =>
        await programs.Run(action, [Program, .. arguments], cancellationToken).ConfigureAwait(false);

    /// <summary>Sets the cloud-init data of a guest on standard input, because every account of the host can read the arguments of a program.</summary>
    /// <param name="guest">The name of the guest.</param>
    /// <param name="content">The data.</param>
    /// <param name="runtimeDirectory">The private runtime directory of the account.</param>
    /// <param name="cancellationToken">Cancels the run before it starts.</param>
    /// <exception cref="InvalidOperationException">The program failed, or the directory is not for the account only.</exception>
    /// <exception cref="PlatformNotSupportedException">The host does not run Linux.</exception>
    public async Task SetCloudInit(string guest, string content, string? runtimeDirectory, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("This change needs Linux.");
        }

        const string Script = $"exec {Program} config set \"$1\" cloud-init.user-data - < \"$2\"";
        await GuestStaging.Use(
            runtimeDirectory,
            TemplateText.Utf8.GetBytes(content),
            async file => await programs.Run("incus config", ["/usr/bin/sh", "-c", Script, "sh", guest, file], cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reports whether a list of the REST API, which answers with the paths of its objects, names an object.</summary>
    /// <param name="endpoint">The list, such as <c>/1.0/networks</c>.</param>
    /// <param name="name">The name of the object.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The list cannot be read.</exception>
    public async Task<bool> Lists(string endpoint, string name, CancellationToken cancellationToken) =>
        await Query(endpoint, root => IsListed(root, $"{endpoint}/{name}"), cancellationToken).ConfigureAwait(false);

    /// <summary>Reads an object of the REST API.</summary>
    /// <param name="path">The path, such as <c>/1.0/networks/sandboxbr0</c>.</param>
    /// <param name="read">Takes what the caller needs.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The object cannot be read, or has another shape.</exception>
    public async Task<T> Query<T>(string path, Func<JsonElement, T> read, CancellationToken cancellationToken)
    {
        var output = await programs.Ask([Program, "query", path], cancellationToken).ConfigureAwait(false);
        if (output.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"'incus query {path}' failed with exit code {output.ExitCode}, so nothing was changed. {UntrustedText.Shown(output.StandardError)}".TrimEnd());
        }

        try
        {
            using var document = JsonDocument.Parse(output.StandardOutput);
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // WHY: The message of the parser can quote what Incus said.
            throw new InvalidOperationException($"'incus query {path}' did not answer in the form of the REST API of Incus, so nothing was changed.");
        }
    }

    // WHY: A query after a path, such as ?project=default, is not a part of the name.
    private static bool IsListed(JsonElement list, string path) =>
        list.EnumerateArray().Select(static item => item.GetString()?.Split('?')[0]).ToArray().Contains(path, StringComparer.Ordinal);
}
