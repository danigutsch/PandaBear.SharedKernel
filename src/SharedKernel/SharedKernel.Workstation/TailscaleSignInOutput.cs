using System.Text;

namespace SharedKernel.Workstation;

/// <summary>Receives what <c>tailscale up</c> prints while it waits, and finds the address that a person has to open.</summary>
/// <param name="announce">Gets each line, and the address when the line is one.</param>
internal sealed class TailscaleSignInOutput(Action<string, Uri?> announce) : TextWriter
{
    /// <inheritdoc />
    public override Encoding Encoding => Encoding.UTF8;

    /// <inheritdoc />
    public override void WriteLine(string? value)
    {
        if (value?.Trim() is { Length: > 0 } line)
        {
            // WHY: The address goes to the browser through the shell of Windows, which would start a program for another scheme.
            announce(line, Uri.TryCreate(line, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps ? address : null);
        }
    }

    /// <inheritdoc />
    public override Task WriteLineAsync(string? value)
    {
        WriteLine(value);
        return Task.CompletedTask;
    }
}
