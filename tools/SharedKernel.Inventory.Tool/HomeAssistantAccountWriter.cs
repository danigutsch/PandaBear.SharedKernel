using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends the native account commands for planned actions over one owner session.</summary>
internal static class HomeAssistantAccountWriter
{
    private const string ListCommand = "config/auth/list";
    private const string CreateCommand = "config/auth/create";
    private const string UpdateCommand = "config/auth/update";
    private const string DeleteCommand = "config/auth/delete";
    private const string CredentialCommand = "config/auth_provider/homeassistant/create";
    private const string PasswordCommand = "config/auth_provider/homeassistant/admin_change_password";

    /// <summary>Reads every account the appliance lists.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the listing or returned an unusable one.</exception>
    public static async Task<IReadOnlyList<HomeAssistantUser>> List(HomeAssistantSession session, CancellationToken ct)
        => HomeAssistantUser.ParseAll(await session.Call(ListCommand, [], ct).ConfigureAwait(false));

    /// <summary>Runs the actions in order; the owner is never a target because a refused owner stops the run earlier.</summary>
    /// <exception cref="InvalidDataException">The appliance refused a command.</exception>
    public static async Task Apply(HomeAssistantSession session, IReadOnlyList<HomeAssistantAccountAction> actions, IReadOnlyDictionary<string, string> passwords,
        TextWriter output, CancellationToken ct)
    {
        foreach (var action in actions)
        {
            switch (action.Kind)
            {
                case HomeAssistantAccountAction.Create:
                    await Create(session, action.Person, passwords[action.Person.Username], output, ct).ConfigureAwait(false);
                    break;
                case HomeAssistantAccountAction.Promote:
                    await session.Call(UpdateCommand, new JsonObject { ["user_id"] = action.UserId, ["group_ids"] = new JsonArray(HomeAssistantAccountPlanner.AdminGroup) }, ct).ConfigureAwait(false);
                    break;
                default:
                    await session.Call(PasswordCommand, new JsonObject { ["user_id"] = action.UserId, ["password"] = passwords[action.Person.Username] }, ct).ConfigureAwait(false);
                    break;
            }
        }
    }

    /// <exception cref="InvalidDataException">The account or its credential was refused; a half-created account is removed again.</exception>
    private static async Task Create(HomeAssistantSession session, HomeAssistantPerson person, string password, TextWriter output, CancellationToken ct)
    {
        var created = await session.Call(CreateCommand, new JsonObject { ["name"] = person.Name, ["group_ids"] = new JsonArray(HomeAssistantAccountPlanner.AdminGroup) }, ct).ConfigureAwait(false);
        var id = created?["user"]?["id"] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : throw new InvalidDataException("The native Home Assistant response was incomplete or refused.");
        try
        {
            await session.Call(CredentialCommand, new JsonObject { ["user_id"] = id, ["username"] = person.Username, ["password"] = password }, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            // WHY: only the account created a moment ago is removed. Without this a retry would create a second, credential-less duplicate.
            if (!await Discard(session, id, ct).ConfigureAwait(false))
            {
                await output.WriteLineAsync($"Account {person.Username} has no credential and could not be removed; remove it on the appliance.".AsMemory(), ct).ConfigureAwait(false);
            }

            throw;
        }
    }

    private static async Task<bool> Discard(HomeAssistantSession session, string id, CancellationToken ct)
    {
        try
        {
            await session.Call(DeleteCommand, new JsonObject { ["user_id"] = id }, ct).ConfigureAwait(false);
            return true;
        }
        catch (InvalidDataException)
        {
            // WHY: the original refusal is rethrown by the caller; this only reports whether the cleanup worked.
            return false;
        }
    }
}
