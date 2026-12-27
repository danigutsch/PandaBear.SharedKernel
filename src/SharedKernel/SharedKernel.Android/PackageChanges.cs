using System.Globalization;

namespace SharedKernel.Android;

/// <summary>
/// Removes or disables preinstalled packages for one Android user, and undoes that. A receipt in an owner-only directory records the original state
/// before each change, so an interrupted run can be continued or undone. A package that the user installed is refused, and so is one that Android itself
/// needs, such as its shell or its settings.
/// </summary>
public sealed class PackageChanges
{
    private readonly AdbClient _adb;
    private readonly PackageChangeRequest _request;

    /// <summary>Creates the change.</summary>
    /// <param name="adb">The adb program.</param>
    /// <param name="request">The change.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The user is negative, or the hardware serial is a placeholder that many phones report.</exception>
    public PackageChanges(AdbClient adb, PackageChangeRequest request)
    {
        ArgumentNullException.ThrowIfNull(adb);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(request.User, nameof(request));
        if (PhoneHardware.IsPlaceholder(request.HardwareSerial.Value))
        {
            throw new ArgumentException("The hardware serial is a placeholder and does not identify a phone.", nameof(request));
        }

        _adb = adb;
        _request = request;
    }

    /// <summary>Compares the packages with the request, and changes them when the request says so.</summary>
    /// <param name="output">Receives one line for each pending package, with the line of the list and never the name.</param>
    /// <param name="cancellationToken">Cancels the run between two packages.</param>
    /// <returns>The number of packages that differed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The phone, the receipt or a package is not in a state that the run can continue from. The message names the line of the list.</exception>
    /// <exception cref="IOException">The receipt is in use or cannot be written, or the phone could not be read.</exception>
    public async Task<int> Run(TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        RefuseProtected();
        PackageReceipt receipt = new(_request.StateDirectory, _request.HardwareSerial.Value, _request.User);
        var device = await _adb.Open(_request.Serial, cancellationToken).ConfigureAwait(false);
        if (await device.ReadHardwareSerial(cancellationToken).ConfigureAwait(false) != _request.HardwareSerial.Value)
        {
            throw new InvalidOperationException("The attached phone reports another hardware serial.");
        }

        using var held = receipt.Lock(_request.Apply);
        await receipt.Load(cancellationToken).ConfigureAwait(false);
        if (_request.Action == PackageAction.Undo && receipt.Changes.Keys.Except(_request.List.Packages.Select(static package => package.Name), StringComparer.Ordinal).Any())
        {
            throw new InvalidOperationException("The undo needs a list with every package that is still changed. Use the original list.");
        }

        PackageEditor editor = new(new UserPackages(device, _request.HardwareSerial.Value, _request.User), receipt);
        var pending = await Pending(editor, cancellationToken).ConfigureAwait(false);
        if (held is null && receipt.HasLock)
        {
            throw new IOException("Another run started to change the packages. Repeat the preview.");
        }

        await Report(editor, pending, output, cancellationToken).ConfigureAwait(false);
        return pending.Count;
    }

    /// <summary>Refuses a list with a package that must stay. An undo may name one, because it only restores.</summary>
    private void RefuseProtected()
    {
        foreach (var (line, name) in _request.Action == PackageAction.Undo ? [] : _request.List.Packages)
        {
            if (ProtectedPackages.Contains(name) || _request.ProtectedPackages.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Line {line} of the package list names a protected package. Nothing was changed."));
            }
        }
    }

    private async Task<List<(int Line, string Name)>> Pending(PackageEditor editor, CancellationToken cancellationToken)
    {
        List<(int, string)> pending = [];
        foreach (var package in _request.List.Packages)
        {
            if (await At(package.Line, async () => await editor.IsPending(_request.Action, package.Name, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false))
            {
                pending.Add(package);
            }
        }

        return pending;
    }

    private async Task Report(PackageEditor editor, List<(int Line, string Name)> pending, TextWriter output, CancellationToken cancellationToken)
    {
        if (pending.Count > 0 && _request.Action == PackageAction.Remove)
        {
            await output.WriteLineAsync("Android can delete the data of an app when it removes the app. An undo restores the app and whether it is enabled, not its data. Disable the packages to keep their data.".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        var verb = _request.Action switch
        {
            PackageAction.Remove => "remove",
            PackageAction.Disable => "disable",
            _ => "undo",
        };
        foreach (var (line, name) in pending)
        {
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Line {line}: {verb} for Android user {_request.User}.").AsMemory(), cancellationToken).ConfigureAwait(false);
            if (_request.Apply)
            {
                _ = await At(line, async () => await editor.Apply(_request.Action, name, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Runs a step of one package and names its line when the step fails.</summary>
    private static async Task<bool> At(int line, Func<Task<bool>> step)
    {
        try
        {
            return await step().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or TimeoutException)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"Stopped at line {line} of the package list: {exception.Message} Check the phone and repeat the preview."), exception);
        }
    }
}
