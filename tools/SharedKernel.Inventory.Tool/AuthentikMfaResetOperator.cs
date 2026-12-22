using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Deletes the authenticator devices of one declared person, for a lost phone or passkey, so that the login flow walks them through enrolling again. It
/// is a dry run unless <c>--ack</c> is given. Only declared people can be reset, so an undeclared account such as a service identity never loses its
/// devices to this command, and an unknown device class refuses the whole reset.
/// </summary>
internal static class AuthentikMfaResetOperator
{
    /// <summary>Registers <c>mfa-reset</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, AuthentikSession session)
    {
        var site = new SiteOption(AuthentikPeopleCommandLine.SiteDescription);
        var person = new Option<string>("--person") { Required = true, Description = "The declared username whose devices are deleted." };
        var ack = new Option<bool>("--ack") { Description = "Actually delete. Without it nothing changes." };
        var command = new Command("mfa-reset", "Delete one declared person's authenticator devices so that they enroll again at their next login. A dry run without --ack.") { site, person, ack };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("people", static declared => declared.People is not null, AuthentikRole.Delegate),
            async (api, declared, token) => await Reset(args.InvocationConfiguration, api, declared.People!, args.GetRequiredValue(person), args.GetValue(ack), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static async Task<int> Reset(InvocationConfiguration io, AuthentikApi api, AuthentikPeopleDeclaration declaration, string username, bool ack, CancellationToken ct)
    {
        var output = io.Output;
        var declared = declaration.Members.FirstOrDefault(person => person.Username == username);
        var users = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var account = users.FirstOrDefault(user => user.Username == username);
        if (declared is null || account is null)
        {
            await output.WriteLineAsync((declared is null ? $"REFUSED {username}: not declared, refusing (declared people only)" : $"REFUSED {username}: declared but not in Authentik, run apply first").AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var (devices, unsupported) = await AuthentikDevices.Read(api, account.Pk, ct).ConfigureAwait(false);
        foreach (var name in unsupported)
        {
            await output.WriteLineAsync($"WARN {username}: unknown authenticator class {name}".AsMemory(), ct).ConfigureAwait(false);
        }

        if (unsupported.Count > 0)
        {
            await output.WriteLineAsync($"REFUSED {username}: refusing to reset while a device of an unknown class exists, nothing was changed".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        await Describe(output, declaration, declared, devices, ack, ct).ConfigureAwait(false);
        if (!ack || devices.Count == 0)
        {
            return 0;
        }

        foreach (var device in devices)
        {
            await api.Send(HttpMethod.Delete, $"authenticators/admin/{device.Endpoint}/{Uri.EscapeDataString(device.Pk)}/", null, ct).ConfigureAwait(false);
            await output.WriteLineAsync($"OK {username}: deleted {device.Type} \"{device.Name}\"".AsMemory(), ct).ConfigureAwait(false);
        }

        var remaining = await AuthentikDevices.Read(api, account.Pk, ct).ConfigureAwait(false);
        var left = remaining.Devices.Count;
        var report = new SmokeReport(io, ct);
        await report.Add(left == 0 ? SmokeVerdict.Pass($"{username}: reset done, they enroll a new device at their next login") : SmokeVerdict.Fail($"{username}: {left} device(s) remain after the reset")).ConfigureAwait(false);
        return report.ExitCode;
    }

    private static async Task Describe(TextWriter output, AuthentikPeopleDeclaration declaration, AuthentikPerson person, IReadOnlyList<AuthentikDevice> devices, bool ack, CancellationToken ct)
    {
        if (devices.Count == 0)
        {
            await output.WriteLineAsync($"OK {person.Username}: no authenticator devices, nothing to delete".AsMemory(), ct).ConfigureAwait(false);
            return;
        }

        await output.WriteLineAsync($"{(ack ? "APPLY" : "DRY-RUN")} {person.Username}: {(ack ? "deleting" : "WOULD delete")} {devices.Count} device(s)".AsMemory(), ct).ConfigureAwait(false);
        foreach (var device in devices)
        {
            await output.WriteLineAsync($"  - {device.Type} \"{device.Name}\" (created {device.Created})".AsMemory(), ct).ConfigureAwait(false);
        }

        if (devices.Any(static device => device.Endpoint == "static"))
        {
            await output.WriteLineAsync($"WARN {person.Username}: this also deletes their paper-code device. Codes already spent must not be issued again: rotate the paper codes before re-issuing a set.".AsMemory(), ct).ConfigureAwait(false);
        }

        if (declaration.AdminGroup is { } admin && person.Groups.Contains(admin, StringComparer.Ordinal))
        {
            await output.WriteLineAsync($"WARN {person.Username}: a {admin} member is left with no second factor, so a step-up stage that denies an unconfigured account keeps every admin surface closed to them until they enroll again. Make sure they can complete the enrollment.".AsMemory(), ct).ConfigureAwait(false);
        }

        if (!ack)
        {
            await output.WriteLineAsync("Nothing was changed. Run again with --ack to delete.".AsMemory(), ct).ConfigureAwait(false);
        }
    }
}
