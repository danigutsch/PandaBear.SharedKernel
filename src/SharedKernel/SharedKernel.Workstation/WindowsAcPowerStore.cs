using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// The power schemes of the Windows host that runs it, with the marker in the registry. Writing needs an elevated process.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed partial class WindowsAcPowerStore : IAcPowerStore
{
    private static readonly Guid SleepGroup = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");

    private readonly string _markerKey;
    private readonly BoundedProcessRunner _runner = new(TimeSpan.FromSeconds(30));

    /// <summary>Creates the store.</summary>
    /// <param name="markerKey">The key below <c>HKEY_LOCAL_MACHINE</c> of <see cref="AcPowerDeclaration.MarkerKey"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="markerKey"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="markerKey"/> is not a key of its own below <c>SOFTWARE</c>.</exception>
    public WindowsAcPowerStore(string markerKey)
    {
        ArgumentNullException.ThrowIfNull(markerKey);
        if (!AcPowerDeclaration.IsMarkerKey(markerKey))
        {
            throw new ArgumentException("The key must have a vendor and a name below SOFTWARE.", nameof(markerKey));
        }

        _markerKey = markerKey;
    }

    /// <inheritdoc />
    public Guid ActiveScheme()
    {
        Check(PowerGetActiveScheme(0, out var address));
        try
        {
            return Marshal.PtrToStructure<Guid>(address);
        }
        finally
        {
            _ = LocalFree(address);
        }
    }

    /// <inheritdoc />
    public uint Read(Guid scheme, Guid setting)
    {
        Check(PowerReadACValueIndex(0, in scheme, in SleepGroup, in setting, out var seconds));
        return seconds;
    }

    /// <inheritdoc />
    public void Write(Guid scheme, Guid setting, uint seconds) =>
        Check(PowerWriteACValueIndex(0, in scheme, in SleepGroup, in setting, seconds));

    /// <inheritdoc />
    public bool NeedsActivation(Guid scheme)
    {
        using var key = Registry.LocalMachine.OpenSubKey(_markerKey);
        return key?.GetValue(scheme.ToString("D")) is not null;
    }

    /// <inheritdoc />
    public void SetPending(Guid scheme, bool pending)
    {
        using var key = Registry.LocalMachine.CreateSubKey(_markerKey, writable: true);
        if (pending)
        {
            key.SetValue(scheme.ToString("D"), 1, RegistryValueKind.DWord);
        }
        else
        {
            key.DeleteValue(scheme.ToString("D"), throwOnMissingValue: false);
        }
    }

    /// <inheritdoc />
    public async Task ActivateCurrent(CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(Path.Join(Environment.SystemDirectory, "powercfg.exe"), "/setactive", "SCHEME_CURRENT");
        await HostProgram.Output(_runner, startInfo, "powercfg /setactive", cancellationToken).ConfigureAwait(false);
    }

    private static void Check(uint code)
    {
        if (code != 0)
        {
            throw new Win32Exception(unchecked((int)code));
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(nint rootPowerKey, out nint activePolicy);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadACValueIndex(nint rootPowerKey, in Guid scheme, in Guid group, in Guid setting, out uint value);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("powrprof.dll")]
    private static partial uint PowerWriteACValueIndex(nint rootPowerKey, in Guid scheme, in Guid group, in Guid setting, uint value);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
