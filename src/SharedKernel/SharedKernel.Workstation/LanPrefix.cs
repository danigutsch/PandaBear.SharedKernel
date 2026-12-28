using System.Globalization;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>The prefix of the local network. It is private, and it is the only value of a delivered file that root gets as an argument.</summary>
/// <param name="Text">The canonical text, such as <c>192.168.7.0/24</c>.</param>
/// <param name="Range">The network.</param>
internal sealed record LanPrefix(string Text, Ipv4Range Range)
{
    /// <summary>Gets the length of the longest routes that the rule skips.</summary>
    // WHY: The connection can serve other networks too. A route there that is wider than the prefix, such as the default route, must not take its traffic.
    public int Suppressed => Range.Prefix - 1;

    /// <summary>Reads the prefix from the content of its file.</summary>
    /// <param name="content">The content.</param>
    /// <param name="file">The name of the file, for the message.</param>
    /// <returns>The prefix, or <see langword="null"/> when the file is empty or has only line breaks.</returns>
    /// <exception cref="InvalidOperationException">The file holds something else. The message does not quote it.</exception>
    public static LanPrefix? Parse(ReadOnlySpan<byte> content, string file)
    {
        // WHY: Bytes that are not UTF-8 become characters that no prefix has.
        var text = Encoding.UTF8.GetString(content).TrimEnd('\r', '\n');
        return text.Length == 0 ? null
            : Ipv4Range.TryParse(text, out var range) && range is { IsPrivate: true, Prefix: >= 8 and <= 30 }
                && string.Create(CultureInfo.InvariantCulture, $"{Ipv4Range.Text(range.Network)}/{range.Prefix}") == text
                ? new LanPrefix(text, range)
                : throw new InvalidOperationException(
                    $"{file} must hold one private IPv4 network of RFC 1918 in CIDR notation, from /8 to /30 and without host bits, and nothing else.");
    }

    /// <summary>Runs a program that must succeed, and returns its standard output. A failure does not quote the prefix.</summary>
    /// <param name="runner">Runs the program.</param>
    /// <param name="action">What the program does, for the message of a failure.</param>
    /// <param name="program">The absolute path of the program.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The program exited with a non-zero code.</exception>
    public async Task<string> Run(IProcessRunner runner, string action, string program, string[] arguments, CancellationToken cancellationToken)
    {
        var output = await runner.Run(HostProgram.StartInfo(program, arguments), null, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 ? output.StandardOutput : throw Failed(action, output);
    }

    /// <summary>Creates the error of a program that failed, without the prefix.</summary>
    public InvalidOperationException Failed(string action, ProcessOutput output) => HostProgram.Failed(
        action, new ProcessOutput(output.ExitCode, output.StandardOutput, output.StandardError.Replace(Text, "<prefix>", StringComparison.Ordinal)));
}
