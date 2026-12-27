using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Android;

/// <summary>Brings a rendered and reviewed file to a phone. Both ways need a person at the phone, who confirms the import in Obtainium.</summary>
public sealed class ObtainiumDelivery
{
    private const string NoFile = "missing";
    private const int MaxReplyBytes = 256 * 1024;

    private const string CheckTarget = """
        set -eu
        IFS= read -r target
        cd "${target%/*}"
        [ -x . ] && [ -r . ] || exit 1
        [ ! -L "$target" ] && { [ ! -e "$target" ] || [ -f "$target" ]; } || exit 1
        """;

    private const string ReadDigest = CheckTarget + "\n" + """
        if [ -f "$target" ]; then
            actual=$(sha256sum < "$target")
            printf '%s\n' "${actual%% *}"
        else
            echo missing
        fi
        """;

    private const string Publish = CheckTarget + "\n" + """
        IFS= read -r expected
        stage=$(mktemp -d -p . .obtainium-import.XXXXXXXX)
        staged="$stage/${target##*/}"
        trap 'rm -f -- "$staged"; rmdir -- "$stage"' EXIT
        trap 'exit 1' HUP INT TERM
        cat > "$staged"
        actual=$(sha256sum < "$staged")
        [ "${actual%% *}" = "$expected" ] || exit 1
        [ ! -L "$target" ] && { [ ! -e "$target" ] || [ -f "$target" ]; } || exit 1
        # Toybox of Android 9 has no mv -T. A move into the current directory keeps the checked name.
        mv -f -- "$staged" .
        """;

    private const string OpenLink = """
        set -eu
        IFS= read -r package
        IFS= read -r link
        input keyevent KEYCODE_HOME
        sleep 1
        am start -W -a android.intent.action.VIEW -p "$package" -d "$link"
        """;

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    private readonly AdbDevice _device;
    private readonly ObtainiumSettings _settings;
    private readonly TimeProvider _time;

    /// <summary>Creates a delivery to one phone.</summary>
    /// <param name="device">The phone.</param>
    /// <param name="settings">The package and the paths on the phone.</param>
    /// <param name="time">The clock of the waiting times.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ObtainiumDelivery(AdbDevice device, ObtainiumSettings settings, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(time);
        _device = device;
        _settings = settings;
        _time = time;
    }

    /// <summary>Counts the links of a rendered link file.</summary>
    /// <param name="linkFile">The rendered file.</param>
    /// <exception cref="InvalidOperationException">The file is not a rendered link file.</exception>
    public static int CountLinks(ReadOnlySpan<byte> linkFile) => ObtainiumLinks.Read(linkFile).Count;

    /// <summary>Reports whether the import file on the phone has exactly this content.</summary>
    /// <param name="importFile">The rendered file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="IOException">The directory cannot be read, or the target is a symbolic link or not a file.</exception>
    /// <exception cref="InvalidOperationException">The answer of the phone is not a digest.</exception>
    public async Task<bool> IsImportCurrent(ReadOnlyMemory<byte> importFile, CancellationToken cancellationToken)
    {
        var reply = await _device.Read(ReadDigest, Line(_settings.ImportFile), MaxReplyBytes, cancellationToken).ConfigureAwait(false);
        var current = reply.Trim();
        return current == NoFile || (current.Length == 64 && current.All(char.IsAsciiHexDigitLower))
            ? current == Digest(importFile)
            : throw new InvalidOperationException("The phone did not return a digest.");
    }

    /// <summary>
    /// Copies the import file to the phone. The phone checks the digest of a staged copy before the copy replaces the target, and the target is read
    /// again afterwards. After a failure the previous file is still there. Other apps with access to shared storage can read the file.
    /// </summary>
    /// <param name="importFile">The rendered file.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <exception cref="IOException">The phone refused the copy, or the file differs afterwards.</exception>
    public async Task CopyImport(ReadOnlyMemory<byte> importFile, CancellationToken cancellationToken)
    {
        byte[] input = [.. Line(_settings.ImportFile), .. Line(Digest(importFile)), .. importFile.Span];
        _ = await _device.Read(Publish, input, MaxReplyBytes, cancellationToken).ConfigureAwait(false);
        if (!await IsImportCurrent(importFile, cancellationToken).ConfigureAwait(false))
        {
            throw new IOException("The import file on the phone differs from the one that was sent.");
        }
    }

    /// <summary>Counts the links whose result the phone does not show yet.</summary>
    /// <param name="linkFile">The rendered link file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="IOException">The state of Obtainium cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The file or the state is invalid.</exception>
    public async Task<int> CountPendingLinks(ReadOnlyMemory<byte> linkFile, CancellationToken cancellationToken)
    {
        var links = ObtainiumLinks.Read(linkFile.Span);
        var mirror = await ObtainiumMirror.Read(_device, _settings, cancellationToken).ConfigureAwait(false);
        return links.Count(link => !mirror.Shows(link));
    }

    /// <summary>Opens each pending link on the phone and waits until Obtainium shows its result, before it opens the next one.</summary>
    /// <param name="linkFile">The rendered link file.</param>
    /// <param name="timeout">The longest wait for a person to confirm one link.</param>
    /// <param name="output">Receives a line for each opened link. No line holds a link.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A link could not be opened or was not confirmed in time. The message names its position, and a further run skips the confirmed links.</exception>
    /// <exception cref="IOException">The state of Obtainium cannot be read.</exception>
    public async Task OpenLinks(ReadOnlyMemory<byte> linkFile, TimeSpan timeout, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        var links = ObtainiumLinks.Read(linkFile.Span);
        var mirror = await ObtainiumMirror.Read(_device, _settings, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < links.Count; index++)
        {
            if (mirror.Shows(links[index]))
            {
                continue;
            }

            var position = string.Create(CultureInfo.InvariantCulture, $"link {index + 1} of {links.Count}");
            mirror = await Open(links[index], position, timeout, output, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ObtainiumMirror> Open(ObtainiumLink link, string position, TimeSpan timeout, TextWriter output, CancellationToken cancellationToken)
    {
        var reply = await _device.Run(OpenLink, Line(_settings.Package + "\n" + link.Text), MaxReplyBytes, cancellationToken).ConfigureAwait(false);
        if (reply.ExitCode != 0 || !reply.Output.Split('\n', StringSplitOptions.TrimEntries).Contains("Status: ok", StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"Stopped at {position}: the phone did not open Obtainium. Check the phone and run the command again.");
        }

        await output.WriteLineAsync($"Confirm {position} on the phone.".AsMemory(), cancellationToken).ConfigureAwait(false);
        using CancellationTokenSource limit = new(timeout, _time);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            while (true)
            {
                var mirror = await ObtainiumMirror.Read(_device, _settings, waiting.Token).ConfigureAwait(false);
                if (mirror.Shows(link))
                {
                    return mirror;
                }

                await Task.Delay(PollInterval, _time, waiting.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException($"Stopped at {position}: the phone did not show the result in time. Check the phone; a further run skips what it already shows.");
        }
    }

    private static byte[] Line(string text) => Encoding.UTF8.GetBytes(text + "\n");

    private static string Digest(ReadOnlyMemory<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content.Span));
}
