using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SharedKernel.Workstation;

/// <summary>The fonts of the account that runs the process.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsFontStore : IFontStore
{
    private const nint AllWindows = 0xFFFF;
    private const uint FontChange = 0x001D;

    /// <summary>Gets the key below <c>HKEY_CURRENT_USER</c> with the fonts. Only a test changes it.</summary>
    public string Key { get; init; } = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";

    /// <inheritdoc />
    public string? Registered(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return key?.GetValue(name) as string;
    }

    /// <inheritdoc />
    public void Register(string name, string file)
    {
        // WHY: Windows reads the registry only at a sign-in. A program that starts before it finds the font through this call, which also refuses
        // a file that is no font before the entry exists.
        if (AddFontResource(file) == 0)
        {
            throw new InvalidOperationException($"Windows does not accept {file} as a font.");
        }

        using (var key = Registry.CurrentUser.CreateSubKey(Key, writable: true))
        {
            key.SetValue(name, file, RegistryValueKind.String);
        }

        _ = SendNotifyMessage(AllWindows, FontChange, 0, 0);
    }

    [LibraryImport("gdi32.dll", EntryPoint = "AddFontResourceW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int AddFontResource(string file);

    [LibraryImport("user32.dll", EntryPoint = "SendNotifyMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SendNotifyMessage(nint window, uint message, nint wide, nint @long);
}
