using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Measures both ways to break a connection on macOS. Temporary: it always fails there, so that the log shows the counts.</summary>
[Trait(TestTraitNames.CapabilityName, "Workstation")]
[UnsupportedOSPlatform("windows")]
public sealed class PipeSetupMeasurementTests
{
    /// <summary>Gets a value indicating whether the host is a Mac.</summary>
    public static bool IsMac => OperatingSystem.IsMacOS();

    [Fact(Skip = "The measurement needs macOS.", SkipUnless = nameof(IsMac))]
    public async Task The_counts_are_shown()
    {
        // Arrange
        const string Script = """
            d=$(mktemp -d); old=0; new=0; pipe=0; i=0
            while [ $i -lt 500 ]; do i=$((i+1))
              perl -e 'alarm 5; exec @ARGV' /bin/sh -c 'mkfifo "$1/g"; (: < "$1/g") & exec 2> "$1/g"; wait; rm "$1/g"; : > "$1/ok"' x "$d" 2>>"$d/err"; [ -e "$d/ok" ] || old=$((old+1)); rm -f "$d/ok" "$d/g"
              perl -e 'alarm 5; exec @ARGV' /bin/sh -c 'mkfifo "$1/g"; exec 3<> "$1/g"; exec 2> "$1/g"; exec 3>&-; rm "$1/g"; : > "$1/ok"; trap "" PIPE; printf x >&2 && : > "$1/written"' x "$d"; [ -e "$d/ok" ] || new=$((new+1)); [ ! -e "$d/written" ] || pipe=$((pipe+1)); rm -f "$d/ok" "$d/g" "$d/written"
            done
            echo "old setup failed $old, new setup failed $new, new setup still had a reader $pipe, of $i; $(sort "$d/err" | uniq -c | head -3)"; rm -r "$d"
            """;

        // Act
        var result = await TestProcess.Run("/bin/sh", Path.GetTempPath(), ["-c", Script], TestContext.Current.CancellationToken);

        // Assert
        var counts = result.StandardOutput + result.StandardError;
        counts.ShouldBe("measured");
    }
}
