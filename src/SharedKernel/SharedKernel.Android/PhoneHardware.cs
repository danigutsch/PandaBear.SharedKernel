namespace SharedKernel.Android;

/// <summary>Judges the serial that a phone reports for its hardware, and checks it in the shell that also does the work.</summary>
internal static class PhoneHardware
{
    /// <summary>The exit code of a script that found another phone.</summary>
    public const int OtherPhone = 75;

    /// <summary>The check. The script reads the expected serial into <c>expected</c> before it.</summary>
    public const string Check = "[ \"$(getprop ro.serialno)\" = \"$expected\" ] || exit 75";

    private static readonly string[] Placeholders = ["UNKNOWN", "NULL", "NONE", "0123456789ABCDEF", "1234567890ABCDEF", "0123456789", "1234567890"];

    /// <summary>Reports whether many phones report this serial, so that it identifies none.</summary>
    public static bool IsPlaceholder(string serial) =>
        serial.Distinct().Take(2).Count() < 2 || Placeholders.Contains(serial, StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the failure of a check that found another phone.</summary>
    public static InvalidOperationException Replaced() => new("Another phone answers now.");
}
