using System.Diagnostics;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asks <c>sops filestatus</c> whether one store is still encrypted. The question needs no key, so no key variable reaches the program. Nothing the program prints
/// is repeated: an error message of a parser can quote the value that it could not parse, and the answer to a plaintext secret must never be the secret.
/// </summary>
/// <param name="sops">The absolute path of <c>sops</c>.</param>
/// <param name="inputType">The store format, passed explicitly because the program otherwise guesses it from the file extension.</param>
/// <param name="runner">Runs the program.</param>
internal sealed class SecretsFileStatus(string sops, string inputType, IProcessRunner runner)
{
    private static readonly string[] WithheldVariables = ["SOPS_AGE_KEY", "SOPS_AGE_KEY_FILE", "SOPS_AGE_KEY_CMD", "SOPS_AGE_SSH_PRIVATE_KEY_FILE"];

    /// <summary>Judges one store.</summary>
    /// <param name="relative">The path to print.</param>
    /// <param name="absolute">The path to give the program.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<SmokeVerdict> Judge(string relative, string absolute, CancellationToken ct)
    {
        var start = new ProcessStartInfo(sops) { UseShellExecute = false };
        start.ArgumentList.Add("filestatus");
        start.ArgumentList.Add("--input-type");
        start.ArgumentList.Add(inputType);
        start.ArgumentList.Add(absolute);
        ProcessEnvironment.RemoveForgeTokens(start);
        ProcessEnvironment.Remove(start, WithheldVariables);
        ProcessOutput run;
        try
        {
            run = await runner.Run(start, null, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
        {
            return SmokeVerdict.Unproven($"{relative}: sops could not be run, so the file is not proven encrypted");
        }

        return run.ExitCode != 0
            ? SmokeVerdict.Unproven($"{relative}: sops could not read the file (exit status {run.ExitCode}), so it is not proven encrypted; what sops said is not repeated")
            : Answer(relative, run.StandardOutput);
    }

    private static SmokeVerdict Answer(string relative, string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            if (document.RootElement is { ValueKind: JsonValueKind.Object } root && root.EnumerateObject().ToArray() is [{ Name: "encrypted", Value: { ValueKind: JsonValueKind.True or JsonValueKind.False } flag }])
            {
                return flag.GetBoolean()
                    ? SmokeVerdict.Pass($"{relative}: sops reports the file encrypted (structure only: recipients and values are other checks)")
                    : SmokeVerdict.Fail($"{relative}: sops reports this file is NOT encrypted. A cleartext secret may be committed; re-encrypt it and rotate the value, because it has been readable");
            }
        }
        catch (JsonException)
        {
            // Unparseable output is reported below as what it is: no answer.
        }

        return SmokeVerdict.Unproven($"{relative}: sops answered something other than an encrypted flag, so the file is not proven encrypted");
    }
}
