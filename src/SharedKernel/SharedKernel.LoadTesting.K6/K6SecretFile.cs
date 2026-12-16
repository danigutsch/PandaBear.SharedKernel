using System.Globalization;
using System.Text;

namespace SharedKernel.LoadTesting.K6;

/// <summary>
/// An env file for the container engine that holds the secrets of one run. It lives in a directory of its own, is readable
/// by the current user only (mode <c>0600</c> in a <c>0700</c> directory on Linux and macOS), and is deleted with its
/// directory when disposed. The engine client reads it, so it is never mounted into the container.
/// </summary>
internal sealed class K6SecretFile : IDisposable
{
    private readonly string _directory;

    private K6SecretFile(string directory, string path)
    {
        _directory = directory;
        Path = path;
    }

    /// <summary>Gets the absolute path of the env file.</summary>
    public string Path { get; }

    /// <summary>Writes the env file, or returns <see langword="null"/> when there is no secret.</summary>
    /// <exception cref="InvalidOperationException">A value contains a line break or a null character, which an env file cannot carry. The message names the variable, never the value.</exception>
    public static K6SecretFile? Create(IReadOnlyList<KeyValuePair<string, string>> secrets)
    {
        if (secrets.Count == 0)
        {
            return null;
        }

        var content = new StringBuilder();
        foreach (var secret in secrets)
        {
            if (secret.Value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
            {
                throw new InvalidOperationException($"The secret {secret.Key} contains a line break or a null character, which a container env file cannot carry.");
            }

            content.Append(secret.Key).Append('=').Append(secret.Value).Append('\n');
        }

        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sharedkernel-k6-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        var path = System.IO.Path.Combine(directory, "secrets.env");
        var file = new K6SecretFile(directory, path);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory);
            }
            else
            {
                Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(path, options))
            {
                stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content.ToString()));
            }

            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Deletes the env file and its directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
