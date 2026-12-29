using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads and writes the prefix policies of Windows with <c>netsh</c>. Windows documents no other way to write them: <c>Get-NetPrefixPolicy</c>
/// only reads. See https://learn.microsoft.com/windows-server/administration/windows-commands/netsh-interface.
/// </summary>
/// <param name="runner">Runs <c>netsh</c>. A write needs an elevated process.</param>
internal sealed class PrefixPolicies(IProcessRunner runner)
{
    /// <summary>The table in use, which ends with the next restart.</summary>
    public const string Active = "active";

    /// <summary>The table that the next restart loads, which is empty until something is stored.</summary>
    public const string Persistent = "persistent";

    /// <summary>Reads a table.</summary>
    /// <exception cref="InvalidOperationException"><c>netsh</c> failed or printed something else.</exception>
    public async Task<PrefixPolicy[]> Read(string store, CancellationToken cancellationToken) => PrefixPolicy.ParseTable(
        await Run($"Reading the {store} prefix policies", ["show", "prefixpolicies", $"store={store}"], cancellationToken).ConfigureAwait(false));

    /// <summary>Adds a row, or changes the one with the same prefix.</summary>
    /// <param name="action"><c>add</c> for a prefix that no table has, otherwise <c>set</c>.</param>
    /// <param name="row">The row.</param>
    /// <param name="store">The table.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException"><c>netsh</c> failed.</exception>
    public async Task Write(string action, PrefixPolicy row, string store, CancellationToken cancellationToken) => await Run(
        $"Writing the {store} prefix policy {row.Text}",
        [
            action, "prefixpolicy", row.Text, row.Precedence.ToString(CultureInfo.InvariantCulture), row.Label.ToString(CultureInfo.InvariantCulture),
            $"store={store}",
        ],
        cancellationToken).ConfigureAwait(false);

    private async Task<string> Run(string action, string[] arguments, CancellationToken cancellationToken) =>
        await Netsh.Run(runner, action, ["interface", "ipv6", .. arguments], cancellationToken).ConfigureAwait(false);
}
