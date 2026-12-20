using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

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
    public static void AddCommands(Command parent, AdminPasswordOperator? operation = null)
    {
        var controller = operation ?? new();
        DeclaredStateCommand.Add(parent, "Private versioned administrator password declaration.",
        [
            new("verify", "Require that the declared password authenticates; nothing is changed."),
            new("apply", "Change the password from a previous value to the declared one, then prove it."),
        ], async (args, verb, site, ct) => await controller.Run(args.InvocationConfiguration, verb, site, ct).ConfigureAwait(false));
    }

    private async Task<int> Run(InvocationConfiguration io, string verb, string path, CancellationToken ct)
    {
        AdminPasswordDeclaration site;
        try
        {
            site = await AdminPasswordDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync("Invalid Technitium administrator password declaration.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var read = readSecret ?? SiteCustody.Read;
        var desired = read(site.Admin.PasswordRef);
        if (string.IsNullOrEmpty(desired))
        {
            await io.Error.WriteLineAsync("The reference of the desired password is unset or empty.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var candidates = site.Previous.Select(read).OfType<string>().Where(value => value.Length > 0 && value != desired).Distinct(StringComparer.Ordinal).ToList();
        try
        {
            using var handler = (openTransport ?? OperatorHttp.Handler)();
            using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = site.Admin.Origin };
            var (code, message) = await new AdminPasswordChange(new(http), site.Admin.User, desired, candidates).Run(verb == "apply", ct).ConfigureAwait(false);
            await (code == 0 ? io.Output : io.Error).WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
            return code;
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            await io.Error.WriteLineAsync("UNPROVEN Technitium did not give a recognisable answer. Check the server and whether the password was changed before retrying.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
