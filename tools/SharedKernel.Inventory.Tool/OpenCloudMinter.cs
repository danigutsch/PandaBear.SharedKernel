using System.Net.Http.Headers;

namespace SharedKernel.Inventory.Tool;

/// <summary>Turns impersonation on, mints one token for an account and turns impersonation back off whatever happens.</summary>
/// <remarks>
/// With impersonation on, any administrator session can mint a token as any account, and a token outlives the account being disabled in the identity
/// provider. The switch is therefore on for one request only. A failure at any point puts it back, and a failure to put it back is reported loudly with
/// the steps that repair it, and withholds the token.
/// </remarks>
internal sealed class OpenCloudMinter(OpenCloudSwitchRunner switches, OpenCloudAppTokenApi api)
{
    /// <summary>Mints a token for <paramref name="user"/> using the administrator's credential.</summary>
    internal async Task<OpenCloudMintOutcome> Mint(AuthenticationHeaderValue admin, string user, string expiry, CancellationToken ct)
    {
        // Turning the switch on restarts the service, so an administrator credential that would be refused is found out before that.
        try
        {
            _ = await api.List(admin, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            return OpenCloudMintOutcome.Failed("The administrator credential was refused or OpenCloud did not answer, so impersonation was not turned on.");
        }

        var enabled = await switches.Enable(ct).ConfigureAwait(false);
        if (enabled == OpenCloudSwitchResult.Untouched)
        {
            return OpenCloudMintOutcome.Failed("The first step that enables impersonation failed, so nothing was changed.");
        }

        if (enabled == OpenCloudSwitchResult.Landed)
        {
            return OpenCloudMintOutcome.Failed(await switches.Disable().ConfigureAwait(false)
                ? "A later step that enables impersonation failed after the new value was stored. The switch was put back."
                : StillOn());
        }

        OpenCloudMinted? minted = null;
        string? failure = null;
        try
        {
            minted = await api.Mint(admin, user, expiry, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            failure = ex is InvalidDataException ? $"Minting failed: {ex.Message}" : "Minting failed: OpenCloud did not give an answer.";
        }
        finally
        {
            if (!await switches.Disable().ConfigureAwait(false))
            {
                minted = null;
                failure = StillOn();
            }
        }

        return new(minted, failure);
    }

    private string StillOn()
        => "IMPERSONATION IS STILL ON: putting the switch back failed. Any administrator session can mint an app token as any account until this is repaired. "
            + $"Run the declared disable steps by hand: {string.Join(" ; ", switches.RepairSteps)}";
}
