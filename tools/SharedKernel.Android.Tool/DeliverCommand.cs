using System.CommandLine;
using System.Globalization;
using System.Security.Cryptography;
using SharedKernel.Processes;
using SharedKernel.Secrets.Tool;

namespace SharedKernel.Android.Tool;

/// <summary>Builds <c>obtainium deliver</c>.</summary>
internal static class DeliverCommand
{
    private const int DefaultTimeout = 120;
    private const int MaxTimeout = 600;

    /// <summary>Creates the command.</summary>
    public static Command Create(string workingDirectory, PhoneHost host) => PhoneCommandLine.Pair(
        "deliver",
        "Bring a rendered and reviewed file to the phone. The file must equal a new rendering of the same inputs.",
        "Report whether the phone already has the import file, or which links are pending.",
        "Copy the import file, or open the pending links one after another. A person confirms each import on the phone.",
        (command, isApply) =>
        {
            ObtainiumInputs inputs = new(command, workingDirectory, host);
            FileOption reviewed = new("--reviewed", workingDirectory) { AcceptsStandardInput = true, Description = "The reviewed file.", HelpName = "file", Required = true };
            var serial = PhoneOptions.Serial();
            var deviceId = PhoneOptions.DeviceId();
            var adb = PhoneOptions.Adb(workingDirectory);
            Option<bool> offline = new("--offline") { Description = "Only count the links of the reviewed file, without the phone. Needs --kind links." };
            Option<int> timeout = new("--ack-timeout") { Description = "The seconds to wait for the confirmation of one link, from 1 to 600. Needs --kind links.", HelpName = "seconds", DefaultValueFactory = static _ => DefaultTimeout };
            foreach (var option in (Option[])[reviewed, serial, deviceId, adb, isApply ? timeout : offline])
            {
                command.Options.Add(option);
            }

            command.Validators.Add(result =>
            {
                if (isApply && result.GetResult(timeout) is not null && result.GetValue(timeout) is < 1 or > MaxTimeout)
                {
                    result.AddError("--ack-timeout must be from 1 to 600.");
                }
            });
            PhoneCommandLine.SetAction(command, async (parseResult, output, cancellationToken) =>
            {
                var isLinks = inputs.IsLinks(parseResult);
                var isOffline = !isApply && parseResult.GetValue(offline);
                if (!isLinks && (isOffline || (isApply && parseResult.GetResult(timeout) is { Implicit: false })))
                {
                    throw new InvalidOperationException("--offline and --ack-timeout need --kind links.");
                }

                PhoneOptions.CheckHardware(parseResult.GetValue(deviceId));
                if (!isApply && inputs.IsEncrypted(parseResult))
                {
                    return await ObtainiumInputs.ReportNotCompared(output).ConfigureAwait(false);
                }

                var content = await ReadReviewed(inputs, parseResult, parseResult.GetRequiredValue(reviewed)!, workingDirectory, host, cancellationToken).ConfigureAwait(false);
                try
                {
                    var count = isLinks ? ObtainiumDelivery.CountLinks(content) : 0;
                    if (isLinks && (isOffline || count == 0))
                    {
                        await PhoneCommandLine.WriteLines(output, string.Create(CultureInfo.InvariantCulture, $"Reviewed links: {count}. The phone was not read.")).ConfigureAwait(false);
                        return ToolExitCodes.Success;
                    }

                    var configuration = await inputs.Configuration(parseResult, cancellationToken).ConfigureAwait(false);
                    var device = await PhoneOptions.Open(
                        host.Adb(parseResult.GetValue(adb)),
                        PhoneOptions.ToSerial(parseResult.GetRequiredValue(serial), "--serial"),
                        PhoneOptions.Expecting(configuration.Adb, parseResult.GetValue(deviceId)),
                        cancellationToken).ConfigureAwait(false);
                    ObtainiumDelivery delivery = new(device, configuration.Obtainium, host.Time);
                    return isLinks
                        ? await DeliverLinks(delivery, content, isApply ? TimeSpan.FromSeconds(parseResult.GetValue(timeout)) : null, output, cancellationToken).ConfigureAwait(false)
                        : await DeliverImport(delivery, content, isApply, output, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(content);
                }
            });
        });

    /// <summary>Reads the reviewed file after comparing it with a new rendering, which is overwritten.</summary>
    private static async Task<byte[]> ReadReviewed(ObtainiumInputs inputs, ParseResult parseResult, string path, string workingDirectory, PhoneHost host, CancellationToken cancellationToken)
    {
        var content = await PhoneCommandLine.ReadInput(path, workingDirectory, host, ObtainiumImport.MaxBytes, cancellationToken).ConfigureAwait(false);
        var isEqual = false;
        try
        {
            var (rendered, _) = await inputs.Render(parseResult, cancellationToken).ConfigureAwait(false);
            isEqual = content.AsSpan().SequenceEqual(rendered);
            CryptographicOperations.ZeroMemory(rendered);
        }
        finally
        {
            if (!isEqual)
            {
                CryptographicOperations.ZeroMemory(content);
            }
        }

        return isEqual ? content : throw new InvalidOperationException("The reviewed file differs from a new rendering of the inputs. Render and review it again.");
    }

    private static async Task<int> DeliverImport(ObtainiumDelivery delivery, byte[] content, bool isApply, TextWriter output, CancellationToken cancellationToken)
    {
        if (await delivery.IsImportCurrent(content, cancellationToken).ConfigureAwait(false))
        {
            await PhoneCommandLine.WriteLines(output, "The phone has the import file.").ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        if (!isApply)
        {
            await PhoneCommandLine.WriteLines(output, "The import file is missing on the phone or differs.").ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }

        await delivery.CopyImport(content, cancellationToken).ConfigureAwait(false);
        await PhoneCommandLine.WriteLines(output, "Copied the import file. Open Import/Export in Obtainium and select it.").ConfigureAwait(false);
        return ToolExitCodes.Success;
    }

    private static async Task<int> DeliverLinks(ObtainiumDelivery delivery, byte[] content, TimeSpan? timeout, TextWriter output, CancellationToken cancellationToken)
    {
        if (timeout is { } limit)
        {
            await delivery.OpenLinks(content, limit, output, cancellationToken).ConfigureAwait(false);
            await PhoneCommandLine.WriteLines(output, "The phone shows the result of every link.").ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        var pending = await delivery.CountPendingLinks(content, cancellationToken).ConfigureAwait(false);
        await PhoneCommandLine.WriteLines(output, string.Create(CultureInfo.InvariantCulture, $"Pending links: {pending}.")).ConfigureAwait(false);
        return pending == 0 ? ToolExitCodes.Success : ToolExitCodes.Failed;
    }
}
