namespace SharedKernel.Android;

/// <summary>What a script on the phone produced. The phone chose every character of it, so escape it before showing it.</summary>
/// <param name="ExitCode">The exit code of the script.</param>
/// <param name="Output">The standard output.</param>
/// <param name="Error">The standard error.</param>
internal sealed record AdbShellOutput(int ExitCode, string Output, string Error);
