using System.Text;
using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates the encrypted volume of the guest, or unlocks it. It formats only a volume that this run created and that carries no signature, and it
/// never touches a volume that <c>/etc/crypttab</c> does not name.
/// </summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestVolumeStep(GuestRun run) : GuestStep("volume", run)
{
    private const string Volumes = "/usr/sbin/lvs";
    private const string CreateVolume = "/usr/sbin/lvcreate";
    private const string Encryption = "/usr/sbin/cryptsetup";
    private const string Table = "/etc/crypttab";
    private const int MinKeyBytes = 32;

    private string? _created;

    /// <inheritdoc />
    protected override async Task<StepObservation> Plan(CancellationToken cancellationToken)
    {
        if (Run.Declaration.Storage.Volume is not { } volume)
        {
            return Run.Programs.Exists(Run.Declaration.Storage.Device)
                ? StepObservation.Satisfied()
                : StepObservation.Blocked($"guestVm.storage.source names {Run.Declaration.Storage.Device}, which this host does not have.");
        }

        Run.Programs.Require(Volumes, CreateVolume, Encryption, GuestPrograms.Signatures);
        var listed = await Run.Programs.Run($"The list of the volume group {volume.VolumeGroup}", [Volumes, "--noheadings", "-o", "lv_name", volume.VolumeGroup], cancellationToken)
            .ConfigureAwait(false);
        var exists = HostProgram.Lines(listed).Contains(volume.LogicalVolume, StringComparer.Ordinal);
        var isRecorded = IsRecorded(await ReadTable(cancellationToken).ConfigureAwait(false), volume.Mapper);
        return (exists, isRecorded) switch
        {
            (true, false) => StepObservation.Blocked(
                $"{volume.Volume} exists but {Table} does not name {volume.Mapper}, so this command did not finish it and does not touch it. If an earlier run stopped part way and the volume holds nothing, remove its signatures with wipefs and the volume with lvremove, and run the command again."),
            (false, true) => StepObservation.Blocked($"{Table} names {volume.Mapper}, but {volume.Volume} does not exist. Check the entry, and remove it when it is stale."),
            (true, true) => StepGuard.Planned(Run.Programs.Exists(volume.Device) ? [] : [Open(volume, $"unlock {volume.Volume}")]),
            _ => StepObservation.Changes(await Create(volume, cancellationToken).ConfigureAwait(false)),
        };
    }

    private static bool IsRecorded(string table, string mapper) =>
        table.Split('\n').Any(line => line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries) is [var name, ..] && name == mapper);

    private async Task<string> ReadTable(CancellationToken cancellationToken) => OperatingSystem.IsWindows()
        ? string.Empty
        : await InstalledFile.ReadSystem(Path.Join(Run.Programs.SystemRoot, Table), cancellationToken).ConfigureAwait(false) is { } file
            ? TemplateText.Decode(file.Content.Span)
            : string.Empty;

    private async Task<IReadOnlyList<PlannedChange>> Create(GuestVolumeSettings volume, CancellationToken cancellationToken)
    {
        List<PlannedChange> changes =
        [
            Elevated($"create the logical volume {volume.Volume} with {volume.Size}", async token =>
            {
                // WHY: LVM would otherwise ask whether to remove an old signature. The next change refuses a volume that has one.
                await Run.Programs.Run(
                    $"The creation of {volume.Volume}",
                    [CreateVolume, "--wipesignatures", "n", "-L", volume.Size, "-n", volume.LogicalVolume, volume.VolumeGroup],
                    token).ConfigureAwait(false);
                _created = await Identity(volume, token).ConfigureAwait(false);
            }),
        ];

        // WHY: A present key stays, because whatever else it unlocks would be lost with it.
        var key = await Run.Programs.Ask(["/usr/bin/test", "-e", volume.KeyFile], cancellationToken).ConfigureAwait(false);
        if (key.ExitCode != 0)
        {
            changes.Add(Elevated($"create the key {volume.KeyFile}, which only root can read", async token => await CreateKey(volume.KeyFile, token).ConfigureAwait(false)));
        }

        changes.Add(Elevated($"encrypt {volume.Volume}", async token => await Format(volume, token).ConfigureAwait(false)));
        changes.Add(Open(volume, $"unlock {volume.Volume}"));
        changes.Add(Elevated($"add {volume.Mapper} to {Table}", async token => await Record(volume, token).ConfigureAwait(false)));
        return changes;
    }

    private PlannedChange Open(GuestVolumeSettings volume, string description) => Elevated(description, async token =>
        await Run.Programs.Run(
            $"The unlocking of {volume.Volume}", [Encryption, "open", "--key-file", volume.KeyFile, "/dev/" + volume.Volume, volume.Mapper], token).ConfigureAwait(false));

    private async Task<string> Identity(GuestVolumeSettings volume, CancellationToken cancellationToken)
    {
        var output = await Run.Programs.Run($"The identity of {volume.Volume}", [Volumes, "--noheadings", "-o", "lv_uuid", volume.Volume], cancellationToken).ConfigureAwait(false);
        return HostProgram.Lines(output) is [var id] ? id : throw new InvalidOperationException($"lvs printed no single identity for {volume.Volume}.");
    }

    /// <summary>Creates the key as root under another name, so that a failure leaves no short key. No other program sees it.</summary>
    private async Task CreateKey(string path, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            SystemFile.RequireDirectories(Run.Programs.SystemRoot, path);
        }

        const string Action = "The creation of the key";
        var draft = path + ".new";
        await Run.Programs.Run(Action, ["/usr/bin/install", "-D", "-m", "0400", "--", "/dev/null", draft], cancellationToken).ConfigureAwait(false);
        await Run.Programs.Run(
            Action, ["/usr/bin/dd", "if=/dev/urandom", "of=" + draft, "bs=64", "count=1", "iflag=fullblock", "conv=notrunc,fsync", "status=none"], cancellationToken).ConfigureAwait(false);
        await Run.Programs.Run(Action, ["/usr/bin/mv", "--no-clobber", "--no-target-directory", "--", draft, path], cancellationToken).ConfigureAwait(false);
    }

    private async Task Format(GuestVolumeSettings volume, CancellationToken cancellationToken)
    {
        // WHY: The plan is older than this moment, and the format cannot be undone.
        if (_created is null || await Identity(volume, cancellationToken).ConfigureAwait(false) != _created)
        {
            throw new InvalidOperationException($"{volume.Volume} is not the volume that this run created, so it was not formatted.");
        }

        var device = "/dev/" + volume.Volume;
        await Run.Programs.RequireBlank(device, cancellationToken).ConfigureAwait(false);
        await RequireKey(volume.KeyFile, cancellationToken).ConfigureAwait(false);
        await Run.Programs.Run(
            $"The encryption of {volume.Volume}", [Encryption, "luksFormat", "--batch-mode", "--type", "luks2", "--key-file", volume.KeyFile, device], cancellationToken)
            .ConfigureAwait(false);
        _created = null;
    }

    private async Task RequireKey(string path, CancellationToken cancellationToken)
    {
        var status = await Run.Programs.Run("The check of the key", ["/usr/bin/stat", "--format=%u:%a:%s", "--", path], cancellationToken).ConfigureAwait(false);
        if (status.Trim().Split(':') is not ["0", "400" or "600", var size] || !int.TryParse(size, out var bytes) || bytes < MinKeyBytes)
        {
            throw new InvalidOperationException($"{path} must belong to root, be closed to everyone else, and have at least {MinKeyBytes} bytes. Nothing was encrypted with it.");
        }
    }

    private async Task Record(GuestVolumeSettings volume, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("This change needs Linux.");
        }

        var output = await Run.Programs.Run($"The identity of the encryption of {volume.Volume}", [Encryption, "luksUUID", "/dev/" + volume.Volume], cancellationToken).ConfigureAwait(false);
        var id = Guid.TryParseExact(output.Trim(), "D", out var parsed) ? parsed : throw new InvalidOperationException($"cryptsetup printed no UUID for {volume.Volume}.");
        var table = await SystemFile.Read(Run.Programs.Observer, Run.Programs.SystemRoot, Table, present => Add(present, $"{volume.Mapper} UUID={id} {volume.KeyFile} luks,nofail"), cancellationToken)
            .ConfigureAwait(false);
        await new SystemFilesChange([table], Run.Programs.Files, Run.Programs.SystemRoot, Run.RuntimeDirectory).Apply(cancellationToken).ConfigureAwait(false);
    }

    private static byte[] Add(InstalledFile? present, string line)
    {
        var table = present is null ? string.Empty : TemplateText.Decode(present.Content.Span);
        return Encoding.UTF8.GetBytes($"{table}{(table is "" or [.., '\n'] ? string.Empty : "\n")}{line}\n");
    }
}
