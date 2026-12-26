using System.CommandLine;
using System.Security.Cryptography;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>obtainium capture</c>.</summary>
internal static class ObtainiumCaptureCommand
{
    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host) => PhoneCommandLine.Pair(
        "capture",
        "Keep the apps that Obtainium tracks on the phone in an encrypted document.",
        "Report whether the document is current. Reads an attached phone and never connects to one.",
        "Encrypt the document again when the apps changed. Connects to a configured endpoint when no phone is attached.",
        (command, isApply) =>
        {
            RootOption root = new(workingDirectory);
            EncryptedCapture capture = new(command, isApply, workingDirectory, host);
            Option<string?> serial = new("--serial") { Description = "The phone, as adb devices lists it, or one configured endpoint. Needed when several phones are attached.", HelpName = "serial" };
            var adb = PhoneOptions.Adb();
            Option<bool> allowAbsent = new("--allow-absent") { Description = "Succeed when no phone is attached, for a timer." };
            var deviceId = PhoneOptions.DeviceId();
            Option<bool> allowEmpty = new("--allow-empty") { Description = "Replace an existing document although Obtainium tracks no app, as after a new installation." };
            foreach (var option in (Option[])[root, serial, deviceId, adb, allowAbsent, allowEmpty])
            {
                command.Options.Add(option);
            }

            PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
            {
                var configuration = await PhoneConfiguration.Read(root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);
                var settings = configuration.Obtainium;
                var document = settings.ExportDocument ?? throw new InvalidOperationException($"{PhoneConfiguration.RelativePath}: $.obtainium.exportDocument is required.");
                var selected = parseResult.GetValue(serial) is { } value ? PhoneOptions.ToSerial(value, "--serial") : null;
                PhoneOptions.CheckHardware(parseResult.GetValue(deviceId));
                var phone = await host.Adb(PhoneOptions.FullPath(parseResult.GetValue(adb), workingDirectory))
                    .Select(configuration.Adb, selected, connect: isApply, cancellationToken).ConfigureAwait(false);
                if (phone.Device is not { } attached)
                {
                    return await ReportMissing(phone.Status, parseResult.GetValue(allowAbsent), output).ConfigureAwait(false);
                }

                var device = PhoneOptions.WithHardware(attached, parseResult.GetValue(deviceId), configuration.Adb);
                var mirror = await ObtainiumMirror.Read(device, settings, cancellationToken).ConfigureAwait(false);
                var stable = mirror.ToSnapshot(settings.SnapshotSchemaVersion, observed: null);
                var snapshot = mirror.ToSnapshot(settings.SnapshotSchemaVersion, host.Time.GetUtcNow());
                try
                {
                    ReplaceSettings replacement = new()
                    {
                        File = document,
                        Plaintext = snapshot,
                        ComparedContent = stable,
                        StateDirectory = string.Empty,
                        ReceiptName = "obtainium-export.receipt",
                        ExactRecipients = settings.ExactRecipients,
                        SameAudienceFiles = settings.SameAudienceDocuments ?? [],
                        Apply = isApply,
                    };
                    if (mirror.IsEmpty && !parseResult.GetValue(allowEmpty) && await capture.WouldReplace(parseResult, replacement, cancellationToken).ConfigureAwait(false))
                    {
                        throw new InvalidOperationException("Obtainium tracks no app on this phone, so the stored export was kept. Pass --allow-empty to replace it.");
                    }

                    return await capture.Store(parseResult, replacement, output, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(stable);
                    CryptographicOperations.ZeroMemory(snapshot);
                }
            });
        });

    private static async Task<int> ReportMissing(PhoneSelectionStatus status, bool isAllowed, TextWriter output)
    {
        if (status == PhoneSelectionStatus.ConnectionPending)
        {
            await PhoneCommandLine.WriteLines(output, "No phone is attached. The apply command would connect to a configured endpoint.").ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }

        await PhoneCommandLine.WriteLines(output, "No selected and authorized phone is attached. Nothing was captured.").ConfigureAwait(false);
        return isAllowed ? ToolExitCodes.Success : ToolExitCodes.NoResult;
    }
}
