using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Testing;

/// <summary>Writes executable POSIX shell scripts that stand in for external tools.</summary>
public static class FakeExecutable
{
    /// <summary>Writes an executable script that creates an empty marker file and exits with code 1.</summary>
    /// <param name="path">The script path; missing parent directories are created.</param>
    /// <param name="marker">The path of the marker file the script creates when it runs.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="marker"/> is <see langword="null"/>.</exception>
    [UnsupportedOSPlatform("windows")]
    public static void WriteMarker(string path, string marker)
    {
        ArgumentNullException.ThrowIfNull(marker);

        WriteScript(path, ": > " + Quote(marker) + "\nexit 1\n");
    }

    /// <summary>Writes an executable <c>/bin/sh</c> script.</summary>
    /// <param name="path">The script path; missing parent directories are created.</param>
    /// <param name="body">The script body placed after the shebang line.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> or <paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">Thrown when <c>/bin/sh</c> cannot write the script.</exception>
    [UnsupportedOSPlatform("windows")]
    public static void WriteScript(string path, string body)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(body);

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // WHY: A program that another test starts while this process has the script open for writing keeps that handle until it
        // replaces itself, and starting the script in that moment fails with "Text file busy". A child process writes the script,
        // so this process never has it open for writing.
        var start = new ProcessStartInfo("/bin/sh")
        {
            RedirectStandardInput = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("umask 077 && cat > \"$1\" && chmod 700 \"$1\"");
        start.ArgumentList.Add("sh");
        start.ArgumentList.Add(path);
        using var writer = Process.Start(start) ?? throw new IOException($"The script {path} cannot be written: /bin/sh did not start.");
        try
        {
            writer.StandardInput.Write("#!/bin/sh\n" + body);
            writer.StandardInput.Close();
        }
        catch (IOException)
        {
            // WHY: A shell that cannot open the script exits before it reads the body, and the pipe then breaks. Its exit
            // code below says why, with the path, where the broken pipe names neither.
        }

        writer.WaitForExit();
        if (writer.ExitCode != 0)
        {
            throw new IOException($"The script {path} cannot be written: /bin/sh exited with code {writer.ExitCode}.");
        }
    }

    /// <summary>Quotes a value for a POSIX shell single-quoted string.</summary>
    /// <param name="value">The value to quote.</param>
    /// <returns>The quoted value.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
    public static string Quote(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }
}
