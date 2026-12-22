using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Mints one runner registration. A mint is never idempotent: every earlier runner row of the same name under the same owner is deleted first, so that two rows
/// of one name never exist, and then a new registration is created. The token is written to an owner-only file that must not exist yet and goes nowhere else.
/// A user registration is minted as that user through a token that is created for the call and deleted again whether or not the mint worked.
/// </summary>
internal static class ForgejoRunnerMint
{
    /// <summary>Mints the registration, as the administrator for an organization and as the user for a user.</summary>
    public static async Task<int> Run(InvocationConfiguration io, ForgejoApi admin, ForgejoRunnerRegistration registration, MintDestination destination, CancellationToken ct)
    {
        if (!registration.IsUser)
        {
            return await Register(io, new(admin), registration, destination, ct).ConfigureAwait(false);
        }

        var tokens = new ForgejoRunnerApi(admin);
        var temporary = await tokens.CreateTemporaryToken(registration.Owner, ct).ConfigureAwait(false);
        var code = 1;
        var cleaned = false;
        try
        {
            code = await Register(io, new(admin.As(temporary.Secret)), registration, destination, ct).ConfigureAwait(false);
        }
        finally
        {
            cleaned = await Discard(io, tokens, registration.Owner, temporary.Id).ConfigureAwait(false);
        }

        return cleaned ? code : 1;
    }

    private static async Task<int> Register(InvocationConfiguration io, ForgejoRunnerApi api, ForgejoRunnerRegistration registration, MintDestination destination, CancellationToken ct)
    {
        var runners = await api.Runners(registration.Scope, ct).ConfigureAwait(false);
        foreach (var row in runners.Where(row => ForgejoApi.OptionalText(row, "name") == registration.Name))
        {
            var id = row["id"] is JsonValue { } value && value.TryGetValue<long>(out var number) ? number : throw new InvalidDataException("A runner has no identifier.");
            await api.Delete(registration.Scope, id, ct).ConfigureAwait(false);
            await io.Output.WriteLineAsync($"Deleted the earlier registration of {registration.Display} (id {id}).".AsMemory(), ct).ConfigureAwait(false);
        }

        (string Uuid, string Token) minted;
        try
        {
            minted = await api.Register(registration.Scope, registration.Name, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            await io.Error.WriteLineAsync($"FAIL {registration.Display}: the forge returned no uuid and token. Any earlier registration of that name was already deleted; run the mint again.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            await destination.Deliver(minted.Token, ct).ConfigureAwait(false);
        }
        catch (IOException)
        {
            await io.Error.WriteLineAsync($"FAIL {registration.Display}: registered as {minted.Uuid}, but the token could not be written to {destination.Where} and is lost. Run the mint again with a new destination; it replaces this registration.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        await io.Output.WriteLineAsync($"OK {registration.Display}: registered as {minted.Uuid}; the token was written to {destination.Where}. Record the uuid with the runner declaration.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static async Task<bool> Discard(InvocationConfiguration io, ForgejoRunnerApi api, string user, long id)
    {
        try
        {
            await api.DeleteTemporaryToken(user, id, CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (OperationFailure.Is(ex, CancellationToken.None))
        {
            await io.Error.WriteLineAsync($"FAIL The temporary token runner-register of user {user} was not deleted. Delete it in the user's applications settings or through the admin API.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return false;
        }
    }
}
