using System.CommandLine;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Preflights both authenticated servers, converges the owned transfer and independently observes the result.</summary>
internal sealed class DnsTransferOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null,
    IExecutableResolver? executables = null, IProcessRunner? processes = null, TimeProvider? clock = null)
{
    /// <summary>Runs a read-only check or an explicitly requested transfer reconciliation.</summary>
    internal async Task<int> Run(InvocationConfiguration io, bool apply, string records, DnsTransferPair pair, CancellationToken ct)
    {
        var inventory = await TechnitiumRecordFile.ReadFile(records, ct).ConfigureAwait(false);
        if (inventory.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(io.Error, invalid);
        }

        var secret = readSecret ?? SiteCustody.Read;
        var left = secret("DNS_TRANSFER_PRIMARY_PASSWORD");
        var right = secret("DNS_TRANSFER_SECONDARY_PASSWORD");
        var key = secret("DNS_TRANSFER_TSIG_SECRET");
        if (!pair.IsValid() || inventory.Value.Count == 0 || string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right) || left == right || string.IsNullOrEmpty(key)
            || AuthoritativeDnsReadback.Open(pair.PrimaryAddress, 53, executables, processes) is not { } primaryRead
            || AuthoritativeDnsReadback.Open(pair.SecondaryAddress, 53, executables, processes) is not { } secondaryRead)
        {
            await io.Error.WriteLineAsync("Supply two distinct DNS authorities, independent administration credentials, a TSIG secret and a native dig installation.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var primaryHttp = Client(pair.PrimaryOrigin);
            using var secondaryHttp = Client(pair.SecondaryOrigin);
            var primary = new TechnitiumApi(primaryHttp);
            var secondary = new TechnitiumApi(secondaryHttp);
            await primary.Login(pair.PrimaryUser, left, ct).ConfigureAwait(false);
            try
            {
                await secondary.Login(pair.SecondaryUser, right, ct).ConfigureAwait(false);
                try
                {
                    return await Execute(io.Output, apply, inventory.Value, pair, Convert.ToBase64String(Encoding.UTF8.GetBytes(key)),
                        new(primary, secondary, primaryRead, secondaryRead), ct).ConfigureAwait(false);
                }
                finally
                {
                    await secondary.Logout(CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally
            {
                await primary.Logout(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (TechnitiumPrivilegeRefusal refusal)
        {
            await io.Error.WriteLineAsync(refusal.Message.AsMemory(), ct).ConfigureAwait(false);
            return TechnitiumPrivilegeRefusal.ExitCode;
        }

        catch (Exception error) when (DnsRecordOperator.IsOperationFailure(error, ct))
        {
            await io.Error.WriteLineAsync("DNS transfer could not complete. Check the two management sessions, native responses and authoritative listeners.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    private HttpClient Client(string value) => new((openTransport ?? DnsRecordOperator.Transport)()) { BaseAddress = new Uri(value) };

    private async Task<int> Execute(TextWriter output, bool apply, IReadOnlyList<PrimaryDnsZone> zones, DnsTransferPair pair, string key,
        DnsTransferSession session, CancellationToken ct)
    {
        var initial = await DnsTransferPlan.Read(zones, pair, key, session.Primary, session.Secondary, ct).ConfigureAwait(false);
        if (initial.Blocked || (!apply && !initial.Ready))
        {
            return await initial.Report(output, false, false, null, ct).ConfigureAwait(false);
        }

        if (apply && !initial.Ready)
        {
            await DnsTransferKeys.Ensure(session.Primary, pair.KeyName, key, ct).ConfigureAwait(false);
            await DnsTransferKeys.Ensure(session.Secondary, pair.KeyName, key, ct).ConfigureAwait(false);
            foreach (var zone in initial.Zones)
            {
                await zone.Apply(pair, session.Primary, session.Secondary, ct).ConfigureAwait(false);
            }
        }

        var changed = apply && !initial.Ready;
        var attempts = apply ? 12 : 1;
        for (var attempt = 0; ; attempt++)
        {
            var pending = await DnsTransferObservation.Pending(zones, session.PrimaryReadback, session.SecondaryReadback, ct).ConfigureAwait(false);
            var current = await DnsTransferPlan.Read(zones, pair, key, session.Primary, session.Secondary, ct).ConfigureAwait(false);
            var verified = pending.Count == 0 && current.Ready;
            if (verified || current.Blocked || attempt + 1 == attempts)
            {
                return await current.Report(output, verified, changed, pending.Count, ct).ConfigureAwait(false);
            }

            if (attempt == 0)
            {
                changed |= await current.Resync(session.Secondary, pending, ct).ConfigureAwait(false);
            }

            await Task.Delay(TimeSpan.FromSeconds(1), clock ?? TimeProvider.System, ct).ConfigureAwait(false);
        }
    }
}
