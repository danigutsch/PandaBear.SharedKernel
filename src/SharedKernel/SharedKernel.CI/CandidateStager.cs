using System.Net.Http.Headers;

namespace SharedKernel.CI;

/// <summary>
/// Verifies a pinned package candidate, against a clean library checkout when one is given, then stages its packages from
/// a forge release or a directory in a local feed.
/// </summary>
public sealed class CandidateStager
{
    private readonly CiMachine _machine;
    private readonly Func<HttpMessageHandler> _createHttpHandler;
    private readonly ProductInfoHeaderValue _userAgent;

    /// <summary>Creates the stager.</summary>
    /// <param name="machine">Runs Git; its clock also times the downloads unless <see cref="DownloadTimeProvider"/> is set.</param>
    /// <param name="createHttpHandler">
    /// Creates the handler of one staging run, which disposes it. It should not follow redirects itself: the download
    /// follows at most five, each only to HTTPS.
    /// </param>
    /// <param name="userAgent">Names the caller in every download request, such as <c>sharedkernel-ci/1.0</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public CandidateStager(CiMachine machine, Func<HttpMessageHandler> createHttpHandler, ProductInfoHeaderValue userAgent)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(createHttpHandler);
        ArgumentNullException.ThrowIfNull(userAgent);
        _machine = machine;
        _createHttpHandler = createHttpHandler;
        _userAgent = userAgent;
    }

    /// <summary>Gets the bounds of the downloads; <see cref="CandidateDownloadLimits.Default"/> unless set.</summary>
    public CandidateDownloadLimits Limits { get; init; } = CandidateDownloadLimits.Default;

    /// <summary>Gets the clock that times download requests and retries and ages staging directories; the machine's clock unless set.</summary>
    public TimeProvider? DownloadTimeProvider { get; init; }

    /// <summary>Validates a pin and returns the repository whose release holds its packages.</summary>
    /// <param name="pin">The candidate manifest that the consumer pins.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The repository as <c>owner/name</c>, or <see langword="null"/> when the pin does not name it, as an older one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pin"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The pin is not valid.</exception>
    /// <exception cref="IOException">The pin cannot be read.</exception>
    public static async Task<string?> ReadRepository(string pin, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pin);
        var content = await BoundedFile.Read(pin, CandidatePin.MaxBytes, "The pin " + pin, ct).ConfigureAwait(false);
        return CandidatePin.Parse(content, "The pin " + pin).LibraryRepository;
    }

    /// <summary>Validates pins that share one feed and refuses two that provide the same package, before anything is staged.</summary>
    /// <param name="pins">The candidate manifests that the consumer pins.</param>
    /// <param name="ct">Cancels the reads.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pins"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">A pin is not valid, or two pins have the same file name or provide the same package.</exception>
    /// <exception cref="IOException">A pin cannot be read.</exception>
    public static async Task VerifyTogether(IReadOnlyList<string> pins, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pins);
        var owners = new PackageOwners();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pin in pins)
        {
            if (!names.Add(Path.GetFileName(pin)))
            {
                throw new InvalidDataException($"Two pins are named {Path.GetFileName(pin)}; the feed keeps each pin under its file name.");
            }

            var source = "The pin " + pin;
            owners.Add(source, CandidatePin.Parse(await BoundedFile.Read(pin, CandidatePin.MaxBytes, source, ct).ConfigureAwait(false), source));
        }
    }

    /// <summary>
    /// Validates the pin, checks the SDK lockstep and the library checkout when the request names one, then stages every
    /// missing package and writes the pin as <c>candidate.json</c>. Packages are verified against their pinned SHA-256
    /// hashes before they reach the output, and a different package already there is never overwritten.
    /// </summary>
    /// <param name="request">The pin, the optional checkout, the output, and the feed directory when no release supplies the packages.</param>
    /// <param name="release">The release assets of the forge repository whose <c>v&lt;version&gt;</c> release supplies the packages, or <see langword="null"/> to copy them from <see cref="CandidateStagingRequest.Feed"/>.</param>
    /// <param name="output">Receives the result line, and the note about a release archive that could not be downloaded.</param>
    /// <param name="ct">Cancels Git and the downloads.</param>
    /// <exception cref="ArgumentException">Both or neither of <paramref name="release"/> and the feed are given.</exception>
    /// <exception cref="InvalidOperationException">The pin, the checkout, or the output is refused.</exception>
    /// <exception cref="InvalidDataException">A package or the release manifest does not match the pin.</exception>
    /// <exception cref="HttpRequestException">A download failed.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task Stage(CandidateStagingRequest request, IReleaseAssets? release, TextWriter output, CancellationToken ct) =>
        await Stage(request, release, output, output, ct).ConfigureAwait(false);

    /// <summary>
    /// Validates the pin, checks the SDK lockstep and the library checkout when the request names one, then stages every
    /// missing package and writes the pin as <c>candidate.json</c>. Packages are verified against their pinned SHA-256
    /// hashes before they reach the output, and a different package already there is never overwritten.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Without <see cref="CandidateStagingRequest.LibraryRoot"/> nothing is built from library source, so no
    /// <c>global.json</c> is read and Git does not run: the pinned package hashes, and from a release its
    /// <c>candidate.json</c>, still decide what is staged.
    /// </para>
    /// <para>
    /// A release may hold <see cref="CandidateArchive.FileName"/>, one archive of all its packages. When a package is
    /// missing, the archive is downloaded first and the missing packages it holds are taken from it; the others are
    /// downloaded one by one. A release without the archive, or an archive that cannot be downloaded, does not fail the
    /// staging: every missing package is then downloaded on its own.
    /// </para>
    /// </remarks>
    /// <param name="request">The pin, the optional checkout, the output, and the feed directory when no release supplies the packages.</param>
    /// <param name="release">The release assets of the forge repository whose <c>v&lt;version&gt;</c> release supplies the packages, or <see langword="null"/> to copy them from <see cref="CandidateStagingRequest.Feed"/>.</param>
    /// <param name="output">Receives the result line.</param>
    /// <param name="error">Receives the note about a release archive that could not be downloaded.</param>
    /// <param name="ct">Cancels Git and the downloads.</param>
    /// <exception cref="ArgumentException">Both or neither of <paramref name="release"/> and the feed are given.</exception>
    /// <exception cref="InvalidOperationException">The pin, the checkout, or the output is refused.</exception>
    /// <exception cref="InvalidDataException">A package, the release manifest, or the release archive does not match the pin.</exception>
    /// <exception cref="HttpRequestException">A download failed.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task Stage(CandidateStagingRequest request, IReleaseAssets? release, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        if ((release is null) == (request.Feed is null))
        {
            throw new ArgumentException("Stage from either a release or a feed directory.", nameof(release));
        }

        var services = new CandidateStagingServices(_machine.RunGit, _createHttpHandler, DownloadTimeProvider ?? _machine.TimeProvider, Limits, _userAgent);
        await CandidateStaging.Run(request, release, services, output, error, ct).ConfigureAwait(false);
    }
}
