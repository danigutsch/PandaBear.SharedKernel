namespace SharedKernel.Android;

/// <summary>The packages without which a phone cannot be used, or cannot be repaired through adb.</summary>
internal static class ProtectedPackages
{
    private static readonly string[] Names =
    [
        "com.android.packageinstaller",
        "com.android.permissioncontroller",
        "com.android.phone",
        "com.android.providers.media",
        "com.android.providers.media.module",
        "com.android.providers.settings",
        "com.android.providers.telephony",
        "com.android.settings",
        "com.android.shell",
        "com.android.systemui",
        "com.google.android.packageinstaller",
        "com.google.android.permissioncontroller",
    ];

    /// <summary>Reports whether Android itself needs a package.</summary>
    public static bool Contains(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);
}
