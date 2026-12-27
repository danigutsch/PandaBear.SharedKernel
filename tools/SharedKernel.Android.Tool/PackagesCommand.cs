using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Tool;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>packages remove</c>, <c>packages disable</c> and <c>packages undo</c>.</summary>
internal static class PackagesCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host) => new("packages", "Preinstalled packages of the phone, for one Android user.")
    {
        Create("remove", "Uninstall the packages of a list. Android can delete the data of an app; an undo does not bring it back.", PackageAction.Remove, workingDirectory, host),
        Create("disable", "Disable the packages of a list and keep their data.", PackageAction.Disable, workingDirectory, host),
        Create("undo", "Return changed packages to their original state. Needs the original list.", PackageAction.Undo, workingDirectory, host),
    };

    private static Command Create(string name, string description, PackageAction action, string workingDirectory, PhoneHost host) => PhoneCommandLine.Pair(
        name,
        description,
        "Report the packages that differ, by the line of the list.",
        "Change the packages that differ. A receipt in --state records their original state first.",
        (command, isApply) =>
        {
            RootOption root = new(workingDirectory);
            FileOption list = new("--list", workingDirectory) { AcceptsStandardInput = true, Description = "The reviewed list with one package per line. # starts a comment.", HelpName = "file", Required = true };
            var state = PhoneOptions.State(workingDirectory, "the undo receipt of this phone and user");
            var serial = PhoneOptions.Serial();
            Option<string> deviceId = new("--device-id") { Description = "The serial that the phone reports for its hardware (getprop ro.serialno). A phone with another one is not changed.", HelpName = "serial", Required = true };
            Option<int> user = new("--user") { Description = "The Android user whose packages change.", HelpName = "number", DefaultValueFactory = static _ => 0 };
            var adb = PhoneOptions.Adb(workingDirectory);
            Option<bool> force = new("--force") { Description = "Make the change. Without it the command only reports." };
            var needsForce = isApply && action != PackageAction.Undo;
            foreach (var option in (Option[])[root, list, state, serial, deviceId, user, adb])
            {
                command.Options.Add(option);
            }

            if (needsForce)
            {
                command.Options.Add(force);
            }

            PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
            {
                var content = await PhoneCommandLine.ReadInput(parseResult.GetRequiredValue(list)!, workingDirectory, host, PackageList.MaxBytes, cancellationToken).ConfigureAwait(false);
                var configuration = await PhoneConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
                var makesChange = isApply && (!needsForce || parseResult.GetValue(force));
                PackageChanges changes = new(
                    host.Adb(parseResult.GetValue(adb)),
                    new PackageChangeRequest
                    {
                        Action = action,
                        List = PackageList.Parse(content),
                        Serial = PhoneOptions.ToSerial(parseResult.GetRequiredValue(serial), "--serial"),
                        HardwareSerial = PhoneOptions.ToSerial(parseResult.GetRequiredValue(deviceId), "--device-id"),
                        StateDirectory = parseResult.GetRequiredValue(state)!,
                        User = parseResult.GetValue(user),
                        ProtectedPackages = configuration.Packages.Protected,
                        Apply = makesChange,
                    });
                var count = await changes.Run(output, cancellationToken).ConfigureAwait(false);
                await PhoneCommandLine.WriteLines(output, string.Create(CultureInfo.InvariantCulture, $"{(makesChange ? "Changed" : "Pending")} packages: {count}.")).ConfigureAwait(false);
                if (isApply && !makesChange && count > 0)
                {
                    await PhoneCommandLine.WriteLines(output, "Nothing was changed. Run again with --force to change the packages.").ConfigureAwait(false);
                }

                return makesChange || count == 0 ? ToolExitCodes.Success : ToolExitCodes.Failed;
            });
        });
}
