using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Changes a Technitium administrator password from a known old value to the declared new one and proves the result.</summary>
/// <remarks>
/// Technitium reads its initial password once, so redeploying never changes an existing one. The change needs the current password, so the
/// previous value arrives through its own environment reference. If the desired value already authenticates nothing is sent. If neither the desired
/// nor a previous value authenticates the operator refuses without any change and without further guesses, because the account locks after repeated
/// failures. After a change the desired value must log in and the value that was replaced must not. No password is ever printed.
/// </remarks>
internal sealed class AdminPasswordOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Adds the <c>verify</c> and <c>apply</c> commands.</summary>
    internal static void AddCommands(Command parent, AdminPasswordOperator? operation = null)
    {
        var controller = operation ?? new();
        foreach (var verb in new[] { "verify", "apply" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned administrator password declaration." };
            var command = new Command(verb, verb == "verify" ? "Require that the declared password authenticates; nothing is changed." : "Change the password from a previous value to the declared one, then prove it.") { site };
            command.SetAction((args, ct) => controller.Run(args.InvocationConfiguration, verb, args.GetRequiredValue(site), ct));
            parent.Subcommands.Add(command);
        }
    }

    private async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        AdminPasswordDeclaration site;
        try
        {
            site = await AdminPasswordDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            await io.Error.WriteLineAsync("Invalid Technitium administrator password declaration.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var read = readSecret ?? Environment.GetEnvironmentVariable;
        var desired = read(site.Admin.PasswordRef);
        if (string.IsNullOrEmpty(desired))
        {
            await io.Error.WriteLineAsync("The reference of the desired password is unset or empty.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var candidates = site.Previous.Select(read).OfType<string>().Where(value => value.Length > 0 && value != desired).Distinct(StringComparer.Ordinal).ToList();
        try
        {
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = site.Admin.Origin };
            var (code, message) = await new AdminPasswordChange(new(http, site.Admin.User), desired, candidates).Run(verb == "apply", ct).ConfigureAwait(false);
            await (code == 0 ? io.Output : io.Error).WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
            return code;
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            await io.Error.WriteLineAsync("FAIL Technitium did not give a recognisable answer. Check the server and whether the password was changed before retrying.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }
}
