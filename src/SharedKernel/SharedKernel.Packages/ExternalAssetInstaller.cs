using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Installs the release assets that an <see cref="ExternalsConfiguration"/> declares below a home directory. A plan reads
/// only local files. An apply run downloads each asset that the plan lists, checks it against its SHA-256 before anything
/// reads it, checks the result against its installed pin before it replaces anything, and plans again.
/// </summary>
public sealed class ExternalAssetInstaller
{
    private static readonly TimeSpan DecodeTimeout = TimeSpan.FromMinutes(10);

    private readonly ExternalContentSource _source;
    private readonly ExternalDecoder _decoder;
    private readonly ExternalLimits _limits;
    private readonly string _homeDirectory;
    private readonly string _platform;

    /// <summary>Creates an installer for this host.</summary>
    /// <param name="client">
    /// Sends the downloads and stays owned by the caller. Release hosts redirect, so let it follow HTTPS redirects, and give
    /// it a timeout above the ten minutes that the installer allows for each download.
    /// </param>
    /// <param name="executables">
    /// Finds <c>xz</c> and <c>bzip2</c>, which decode the formats that .NET cannot. They run only on content that passed its
    /// pin, each with a time and an output limit.
    /// </param>
    /// <param name="homeDirectory">The absolute directory that the targets are relative to.</param>
    /// <param name="repositoryRoot">The absolute directory that local sources are relative to.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A directory is not an absolute path.</exception>
    public ExternalAssetInstaller(HttpClient client, IExecutableResolver executables, string homeDirectory, string repositoryRoot)
        : this(client, Decoder(executables), homeDirectory, repositoryRoot, ExternalPlatform.Current, ExternalLimits.Default)
    {
    }

    /// <summary>Creates an installer for the named platform with the given limits.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> or a directory is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A directory is not an absolute path.</exception>
    internal ExternalAssetInstaller(HttpClient client, ExternalDecoder decoder, string homeDirectory, string repositoryRoot, string platform, ExternalLimits limits)
    {
        ArgumentNullException.ThrowIfNull(client);
        _source = new ExternalContentSource(client, PackageReaderSupport.RequireAbsolute(repositoryRoot, nameof(repositoryRoot)), limits.DownloadBytes);
        _decoder = decoder;
        _limits = limits;
        _homeDirectory = PackageReaderSupport.RequireAbsolute(homeDirectory, nameof(homeDirectory));
        _platform = platform;
    }

    /// <summary>
    /// Lists the assets for this platform that are not installed as pinned. It sends no request and starts no program. An
    /// asset whose installed state cannot be read, or whose target cannot take it, is listed with its
    /// <see cref="ExternalAsset.Problem"/>.
    /// </summary>
    /// <param name="configuration">The declared assets.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<ExternalAssetPlan> Plan(ExternalsConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var pending = await Pending(configuration, cancellationToken).ConfigureAwait(false);
        return CreatePlan(configuration, pending);
    }

    /// <summary>
    /// Installs the assets that a new plan lists, then plans again. A failure leaves the previous installation of that asset
    /// in place and does not stop the later ones. The previous tree of a replaced archive is kept beside the target, and
    /// <see cref="ExternalAssetOutcome.Detail"/> names it. An asset with a declared format whose decoding program is missing fails
    /// before anything is downloaded.
    /// </summary>
    /// <param name="configuration">The declared assets.</param>
    /// <param name="cancellationToken">Stops the run; the asset being installed is either complete or unchanged.</param>
    /// <returns>The attempts and the remaining plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configuration"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<ExternalAssetReport> Apply(ExternalsConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var pending = await Pending(configuration, cancellationToken).ConfigureAwait(false);
        var ready = pending.Select(item => item.Asset.Problem ?? MissingDecoder(item.Entry.Compression)).ToArray();
        List<ExternalAssetOutcome> outcomes = [];
        foreach (var ((entry, asset), problem) in pending.Zip(ready))
        {
            cancellationToken.ThrowIfCancellationRequested();
            outcomes.Add(problem is null
                ? await Install(entry, asset, cancellationToken).ConfigureAwait(false)
                : new ExternalAssetOutcome(asset, installed: false, problem) { WaitsForDecoder = asset.Problem is null });
        }

        return new ExternalAssetReport(outcomes, await Plan(configuration, cancellationToken).ConfigureAwait(false));
    }

    private static ExternalDecoder Decoder(IExecutableResolver executables)
    {
        ArgumentNullException.ThrowIfNull(executables);
        return new ExternalDecoder(executables, new BoundedProcessRunner(DecodeTimeout).RunToStreams);
    }

    private ExternalAssetPlan CreatePlan(ExternalsConfiguration configuration, List<(ExternalEntry Entry, ExternalAsset Asset)> pending) =>
        new(ForPlatform(configuration).Count(), pending.Select(static item => item.Asset));

    private IEnumerable<ExternalEntry> ForPlatform(ExternalsConfiguration configuration) =>
        configuration.Entries.Where(entry => entry.Platform is null || string.Equals(entry.Platform, _platform, StringComparison.Ordinal));

    private async Task<List<(ExternalEntry Entry, ExternalAsset Asset)>> Pending(ExternalsConfiguration configuration, CancellationToken cancellationToken)
    {
        List<(ExternalEntry Entry, ExternalAsset Asset)> pending = [];
        foreach (var entry in ForPlatform(configuration))
        {
            if (await Observe(entry, cancellationToken).ConfigureAwait(false) is { } asset)
            {
                pending.Add((entry, asset));
            }
        }

        return pending;
    }

    private async Task<ExternalAsset?> Observe(ExternalEntry entry, CancellationToken cancellationToken)
    {
        string? problem;
        try
        {
            var path = entry.Target.ResolveUnder(_homeDirectory);
            problem = entry.Obstacle(path);
            if (problem is null && await entry.IsInstalled(path, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            problem = exception.Message;
        }

        return new ExternalAsset(entry.Kind, entry.Target.Value, Path.Exists(Path.Combine(_homeDirectory, entry.Target.Value)), problem)
        {
            WaitsForDecoder = problem is null && MissingDecoder(entry.Compression) is not null,
            MayWaitForDecoder = problem is null && entry.UndeclaredCompressions.Any(compression => MissingDecoder(compression) is not null),
        };
    }

    private string? MissingDecoder(ExternalCompression? compression) =>
        compression is not null && !_decoder.IsAvailable(compression) ? compression.MissingMessage : null;

    private async Task<ExternalAssetOutcome> Install(ExternalEntry entry, ExternalAsset asset, CancellationToken cancellationToken)
    {
        try
        {
            var content = await _source.Read(entry, cancellationToken).ConfigureAwait(false);
            if (MissingDecoder(entry.CompressionIn(content)) is { } missing)
            {
                return new ExternalAssetOutcome(asset, installed: false, missing) { WaitsForDecoder = true };
            }

            var path = entry.Target.ResolveUnder(_homeDirectory);
            var note = await entry.Install(path, content, _decoder, _limits, cancellationToken).ConfigureAwait(false);
            return new ExternalAssetOutcome(asset, installed: true, note);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException or HttpRequestException or TimeoutException)
        {
            return new ExternalAssetOutcome(asset, installed: false, exception.Message);
        }
    }
}
