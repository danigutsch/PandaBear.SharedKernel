using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Reads and changes the system files of Nix, and describes the runs of its programs. A failure is an <see cref="InvalidOperationException"/>.</summary>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="privileged">Runs programs through <c>sudo</c>.</param>
/// <param name="homeDirectory">The directory that the programs of Nix start in.</param>
internal sealed class NixSystem(IProcessRunner observer, IProcessRunner privileged, string homeDirectory)
{
    private const string ContentName = "content";
    private static readonly string[] AccountVariables = ["HOME", "USER", "LOGNAME", "TERM"];

    /// <summary>Returns the owner and the raw mode of what exists at <paramref name="path"/> itself, or <see langword="null"/> when nothing does.</summary>
    /// <exception cref="InvalidOperationException">The path cannot be read.</exception>
    public async Task<string?> Status(string path, CancellationToken cancellationToken)
    {
        var status = await AptBootstrap.Command(observer, "stat", ["--format=%u:%f", "--", path], cancellationToken).ConfigureAwait(false);
        if (status.IsSuccess)
        {
            return status.Value.TrimEnd('\n');
        }

        // WHY: Only a path that is certainly absent may be created, moved to, or replaced.
        return status.ErrorDetails!.Detail.Contains("No such file or directory", StringComparison.Ordinal)
            ? null
            : throw new InvalidOperationException($"{path} cannot be read: {status.ErrorDetails.Detail}");
    }

    /// <summary>Reports whether something exists at <paramref name="path"/>, also a link without a target.</summary>
    public async Task<bool> Exists(string path, CancellationToken cancellationToken) => await Status(path, cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>Reports whether <c>test</c> confirms <paramref name="condition"/>, such as <c>-r</c>, for the current account.</summary>
    public async Task<bool> Test(string condition, string path, CancellationToken cancellationToken)
    {
        var test = await AptBootstrap.Command(observer, "test", [condition, path], cancellationToken).ConfigureAwait(false);
        return test.IsSuccess;
    }

    /// <summary>Returns the output of a read-only system program.</summary>
    public async Task<Result<string>> Read(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        await AptBootstrap.Command(observer, tool, arguments, cancellationToken).ConfigureAwait(false);

    /// <summary>Reports whether the file at <paramref name="path"/> has the digest <paramref name="sha256"/> in lower case.</summary>
    public async Task<bool> HasDigest(string path, string sha256, CancellationToken cancellationToken) =>
        await VerifiedCopies.HasDigest(observer, path, sha256, cancellationToken).ConfigureAwait(false);

    /// <summary>Reports whether the content of the file at <paramref name="path"/> ends with <paramref name="text"/>.</summary>
    /// <exception cref="InvalidOperationException">The file cannot be read.</exception>
    public async Task<bool> EndsWith(string path, string text, CancellationToken cancellationToken)
    {
        var length = Encoding.UTF8.GetByteCount(text).ToString(CultureInfo.InvariantCulture);
        var end = await Read("tail", ["--bytes=" + length, "--", path], cancellationToken).ConfigureAwait(false);
        Require(end.ToResult());
        return end.Value == text;
    }

    /// <summary>Runs a system program as root.</summary>
    /// <exception cref="InvalidOperationException">The program fails.</exception>
    public async Task Change(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        Require(await Elevate(tool, arguments, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Appends <paramref name="text"/> to a file that root owns, from a copy that only root can change. The file keeps its content, owner,
    /// and mode, and a missing one is created.
    /// </summary>
    /// <exception cref="InvalidOperationException">The text is not appended.</exception>
    public async Task Append(string path, string text, CancellationToken cancellationToken) => Require(await VerifiedCopies.Use(
        privileged,
        [(ContentName, Encoding.UTF8.GetBytes(text))],
        async (directory, token) => await Elevate(
            "dd", [$"if={directory}/{ContentName}", "of=" + path, "oflag=append", "conv=notrunc,fsync", "status=none"], token).ConfigureAwait(false),
        cancellationToken).ConfigureAwait(false));

    /// <summary>Runs a <c>nix</c> program that reads only the configuration in <paramref name="configurationDirectory"/>.</summary>
    /// <returns>The output of a program that ran, whatever its exit code.</returns>
    /// <exception cref="InvalidOperationException">The program cannot run.</exception>
    public async Task<ProcessOutput> RunNix(string program, string configurationDirectory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var start = Describe(program, arguments);
        start.Environment["NIX_CONF_DIR"] = configurationDirectory;
        start.Environment["NIX_USER_CONF_FILES"] = "/dev/null";
        try
        {
            return await observer.Run(start, null, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException($"nix could not run: {exception.Message}", exception);
        }
    }

    /// <summary>Describes a run as the account with a fixed search path and, of the caller's variables, only those that name the account and its terminal.</summary>
    public ProcessStartInfo Describe(string program, IReadOnlyList<string> arguments)
    {
        var start = PackageReaderSupport.CreateStartInfo(program, arguments);
        start.WorkingDirectory = homeDirectory;
        start.Environment.Clear();
        foreach (var name in AccountVariables)
        {
            if (Environment.GetEnvironmentVariable(name) is { } value)
            {
                start.Environment[name] = value;
            }
        }

        start.Environment["PATH"] = "/usr/sbin:/usr/bin:/sbin:/bin";
        start.Environment["LC_ALL"] = "C";
        return start;
    }

    /// <summary>Throws the detail of a failure.</summary>
    /// <exception cref="InvalidOperationException"><paramref name="result"/> is a failure.</exception>
    private static void Require(Result result)
    {
        if (result.IsFailure)
        {
            throw new InvalidOperationException(result.ErrorDetails.Detail);
        }
    }

    private async Task<Result> Elevate(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var changed = await AptBootstrap.Command(privileged, tool, arguments, cancellationToken).ConfigureAwait(false);
        return changed.ToResult();
    }
}
