using System.Diagnostics;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>The second name of a receipt key that a run leaves behind when it stops between publishing the key and removing its temporary name.</summary>
internal static class LeftoverKey
{
    /// <summary>Links the key of a state directory under a temporary name, sets its age and returns the name.</summary>
    public static string Link(string stateDirectory, TimeSpan age)
    {
        var key = Path.Combine(stateDirectory, ".receipt-key");
        var temporary = Path.Combine(stateDirectory, "..receipt-key.0123456789abcdef0123456789abcdef.tmp");
        using var link = Process.Start("/bin/ln", [key, temporary]);
        link.WaitForExit();
        File.SetLastWriteTimeUtc(key, TimeProvider.System.GetUtcNow().UtcDateTime - age);
        return temporary;
    }
}
