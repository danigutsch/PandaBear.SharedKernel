using System.Runtime.Versioning;

namespace SharedKernel.Workstation;

/// <summary>Reads <c>/etc/crypttab</c>, and adds a line in a way that leaves the old file or the new one, whatever happens.</summary>
/// <param name="programs">Runs the programs.</param>
/// <param name="runtimeDirectory">The private runtime directory of the account.</param>
[SupportedOSPlatform("linux")]
internal sealed class GuestCrypttab(GuestPrograms programs, string? runtimeDirectory)
{
    private const string Table = "/etc/crypttab";

    private const string Draft = Table + ".workstation-new";
    private const string Backup = Table + ".before-workstation";
    private const string Action = "The change of " + Table;
    private const string Sync = "/usr/bin/sync";

    /// <summary>Returns the fields of every line for a name.</summary>
    /// <exception cref="InvalidOperationException">The table is no regular file.</exception>
    /// <exception cref="IOException">The table cannot be read.</exception>
    public async Task<string[][]> Entries(string mapper, CancellationToken cancellationToken) =>
        Entries(await Read(cancellationToken).ConfigureAwait(false), mapper);

    /// <summary>Adds a line for a name that the table does not have. The present table stays beside it as a backup.</summary>
    /// <param name="mapper">The name.</param>
    /// <param name="line">The line.</param>
    /// <param name="cancellationToken">Cancels the change before the next program.</param>
    /// <exception cref="InvalidOperationException">The table names the device already, changed meanwhile, or cannot be replaced safely.</exception>
    /// <exception cref="IOException">The table cannot be read.</exception>
    public async Task Add(string mapper, string line, CancellationToken cancellationToken)
    {
        await SystemFile.RequireProtected(programs.Observer, programs.SystemRoot, Table, cancellationToken).ConfigureAwait(false);
        var present = await Read(cancellationToken).ConfigureAwait(false);
        if (Entries(present, mapper).Length > 0)
        {
            throw new InvalidOperationException($"{Table} names {mapper} already, so nothing was added to it.");
        }

        var text = Text(present);
        var content = TemplateText.Utf8.GetBytes($"{text}{(text is "" or [.., '\n'] ? string.Empty : "\n")}{line}\n");
        await GuestStaging.Use(runtimeDirectory, content, async source => await Replace(source, present, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    private static string Text(InstalledFile? table) => table is null ? string.Empty : TemplateText.Decode(table.Content.Span);

    private static string[][] Entries(InstalledFile? table, string mapper) =>
    [
        .. Text(table).Split('\n')
            .Select(static line => line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields is [var name, ..] && name == mapper),
    ];

    private async Task<InstalledFile?> Read(CancellationToken cancellationToken) =>
        await InstalledFile.ReadSystem(Path.Join(programs.SystemRoot, Table), cancellationToken).ConfigureAwait(false);

    private async Task Replace(string source, InstalledFile? present, CancellationToken cancellationToken)
    {
        try
        {
            await programs.Files.Copy(source, Draft, present?.Mode ?? SystemFile.Mode, cancellationToken).ConfigureAwait(false);

            // WHY: A rename can reach the disk before the content, and a crash would then leave an empty table.
            await programs.Run(Action, [Sync, "--", Draft], cancellationToken).ConfigureAwait(false);
            if (present is not null)
            {
                await programs.Run(Action, ["/usr/bin/cp", "--remove-destination", "--preserve=mode,ownership,timestamps", "--", Table, Backup], cancellationToken).ConfigureAwait(false);
            }

            if (!InstalledFile.AreSame(await Read(cancellationToken).ConfigureAwait(false), present))
            {
                throw new InvalidOperationException($"{Table} changed while it was replaced, and was kept. Run the command again.");
            }

            await programs.Run(Action, ["/usr/bin/mv", "--force", "--no-target-directory", "--", Draft, Table], cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await RemoveDraft().ConfigureAwait(false);
            throw;
        }

        await programs.Run(Action, [Sync, "--", "/etc"], cancellationToken).ConfigureAwait(false);
    }

    private async Task RemoveDraft()
    {
        try
        {
            await programs.Files.Remove(Draft, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            // WHY: The caller needs to know why the change failed, and the next change replaces the draft.
        }
    }
}
