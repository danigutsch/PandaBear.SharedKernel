using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Plans, verifies and applies the first administrator of an Immich instance and its declared settings. <c>plan</c> and <c>verify</c> only read: they never create
/// the administrator. <c>apply</c> creates it only when the instance reports that none exists, merges the declared settings into the live document, reads everything
/// again and succeeds only when the instance then matches.
/// </summary>
internal sealed class ImmichAdminOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly ImmichSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>plan</c>, <c>verify</c> and <c>apply</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommands(Command parent, ImmichAdminOperator? operation = null)
    {
        var worker = operation ?? new();
        foreach (var verb in new[] { "plan", "verify", "apply" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned Immich declaration with an admin section." };
            var command = new Command(verb, verb switch
            {
                "plan" => "List what apply would change, including creating the first administrator. Only reads.",
                "verify" => "Fail when the administrator does not exist or any declared value differs. Only reads.",
                _ => "Create the first administrator when none exists, converge the declared settings, then read again and require a match."
            }) { site };
            command.SetAction((args, ct) => worker.Run(args.InvocationConfiguration, verb, args.GetRequiredValue(site), ct));
            parent.Subcommands.Add(command);
        }
    }

    private static string? NeedsAdmin(ImmichSite site) => site.Admin is null ? "has no admin section." : null;

    private async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
        => await session.Run(io, path, NeedsAdmin, (site, api, read, token) => Execute(io, verb, site, api, read, token), ct).ConfigureAwait(false);

    private static async Task<int> Execute(InvocationConfiguration io, string verb, ImmichSite site, ImmichApi api, Func<string, string?> read, CancellationToken ct)
    {
        var admin = site.Admin!;
        var password = read(admin.PasswordRef);
        var secret = site.Settings.ClientSecretRef is { } reference ? read(reference) : null;
        if (string.IsNullOrWhiteSpace(password) || (site.Settings.ClientSecretRef is not null && string.IsNullOrWhiteSpace(secret)))
        {
            await io.Error.WriteLineAsync("A credential named by the declaration is missing from the environment.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (!await ImmichLogin.IsInitialized(api, ct).ConfigureAwait(false))
        {
            return await Uninitialized(io, verb, site, api, password, secret, ct).ConfigureAwait(false);
        }

        return await SignedIn(io, verb, site, api, password, secret, ct).ConfigureAwait(false);
    }

    private static async Task<int> Uninitialized(InvocationConfiguration io, string verb, ImmichSite site, ImmichApi api, string password, string? secret, CancellationToken ct)
    {
        var admin = site.Admin!;
        if (verb != "apply")
        {
            var label = verb == "plan" ? "PENDING" : "DRIFT";
            await io.Output.WriteLineAsync($"{label} administrator {ForgejoOutputText.Clean(admin.Email)} does not exist; apply creates it".AsMemory(), ct).ConfigureAwait(false);
            if (site.Settings.Want.Count > 0 || site.Settings.ClientSecretRef is not null)
            {
                await io.Output.WriteLineAsync($"{label} settings are read and converged once the administrator exists".AsMemory(), ct).ConfigureAwait(false);
            }

            return verb == "plan" ? 0 : 1;
        }

        await ImmichLogin.SignUp(api, admin, password, ct).ConfigureAwait(false);
        await io.Output.WriteLineAsync($"CHANGED bootstrap administrator {ForgejoOutputText.Clean(admin.Email)}".AsMemory(), ct).ConfigureAwait(false);
        return await SignedIn(io, verb, site, api, password, secret, ct).ConfigureAwait(false);
    }

    private static async Task<int> SignedIn(InvocationConfiguration io, string verb, ImmichSite site, ImmichApi api, string password, string? secret, CancellationToken ct)
    {
        if (!await ImmichLogin.Open(api, site.Admin!, password, ct).ConfigureAwait(false))
        {
            // An administrator exists with another identity or another password. Immich lets the first administrator be created once, so there is nothing to bootstrap; nothing is changed.
            await io.Error.WriteLineAsync("Immich refused the declared administrator credential. An administrator already exists with another identity or password; nothing was changed.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            return await Converge(io, verb, site, api, secret, ct).ConfigureAwait(false);
        }
        finally
        {
            await ImmichLogin.Close(io, api).ConfigureAwait(false);
        }
    }

    private static async Task<int> Converge(InvocationConfiguration io, string verb, ImmichSite site, ImmichApi api, string? secret, CancellationToken ct)
    {
        var state = await ImmichAdminState.Read(api, ct).ConfigureAwait(false);
        var plan = ImmichAdminPlan.Create(site, secret, state);
        if (verb == "apply" && !plan.IsEmpty)
        {
            await ImmichAdminApply.Run(io, api, site, secret, state, plan, ct).ConfigureAwait(false);
            state = await ImmichAdminState.Read(api, ct).ConfigureAwait(false);
            plan = ImmichAdminPlan.Create(site, secret, state);
        }

        var label = verb == "plan" ? "PENDING" : "DRIFT";
        foreach (var line in plan.Lines(label, site.Admin!))
        {
            await io.Output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }

        if (!plan.IsEmpty)
        {
            return verb == "plan" ? 0 : 1;
        }

        await io.Output.WriteLineAsync("OK Immich matches the declared administrator and settings".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
