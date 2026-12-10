using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs <c>jellyfin restore verify</c> and prints the one verdict. Exit codes: 0 the archive is proven, 1 anything else.</summary>
internal static class JellyfinRestoreOperator
{
    /// <summary>Creates the <c>restore</c> command with its <c>verify</c> verb, to be added under the <c>jellyfin</c> command.</summary>
    internal static Command Create()
    {
        var directory = new Option<string>("--directory") { Required = true, Description = "The directory that the Jellyfin backup archive was restored into." };
        var minimum = new Option<int>("--min-users") { DefaultValueFactory = _ => 1, Description = "The fewest accounts that the archive may carry." };
        var deployed = new Option<string?>("--deployed-version") { Description = "The server version that the stack pins, as X.Y.Z; the archive may not be newer." };
        var verify = new Command("verify", "Read-only: open the newest restored Jellyfin backup archive and prove that it is whole, not from a newer server, written with the database and holds accounts. Never changes the directory.") { directory, minimum, deployed };
        verify.SetAction(async (parsed, ct) =>
        {
            var verdict = await JellyfinRestoreChecker.Check(parsed.GetRequiredValue(directory), parsed.GetValue(minimum), parsed.GetValue(deployed), ct).ConfigureAwait(false);
            var io = parsed.InvocationConfiguration;
            await (verdict.Passed ? io.Output : io.Error).WriteLineAsync($"{(verdict.Passed ? "OK" : "FAIL")} {verdict.Message}".AsMemory(), ct).ConfigureAwait(false);
            return verdict.Passed ? 0 : 1;
        });
        var restore = new Command("restore", "Verify a restored Jellyfin backup.") { verify };
        return restore;
    }
}
