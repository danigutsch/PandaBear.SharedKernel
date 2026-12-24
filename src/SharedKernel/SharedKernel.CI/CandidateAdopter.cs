using System.Net.Http.Headers;

namespace SharedKernel.CI;

/// <summary>
/// Moves a consumer repository to a published candidate: it takes the pin from the release, stages the verified packages,
/// sets the version in the central package versions and the tool manifest, and regenerates the lock files.
/// </summary>
public sealed class CandidateAdopter
{
    private readonly CiMachine _machine;
    private readonly Func<HttpMessageHandler> _createHttpHandler;
    private readonly ProductInfoHeaderValue _userAgent;

    /// <summary>Creates the adopter.</summary>
    /// <param name="machine">Runs Git and <c>dotnet restore</c>; its clock also times the downloads unless <see cref="DownloadTimeProvider"/> is set.</param>
    /// <param name="createHttpHandler">
    /// Creates the handler of one group of downloads, which disposes it. It should not follow redirects itself: a download
    /// follows at most five, each only to HTTPS.
    /// </param>
    /// <param name="userAgent">Names the caller in every download request, such as <c>sharedkernel-ci/1.0</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public CandidateAdopter(CiMachine machine, Func<HttpMessageHandler> createHttpHandler, ProductInfoHeaderValue userAgent)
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

    /// <summary>
    /// Reads <c>candidate.json</c> of the release <c>v&lt;version&gt;</c> and lists what the move changes. With
    /// <see cref="CandidateAdoptionRequest.Force"/> it then writes, in this order: the packages, each verified against the
    /// SHA-256 hash in that manifest before it reaches the feed; the version in <c>Directory.Packages.props</c> and in
    /// every <c>PandaBear.SharedKernel.*</c> entry of <c>.config/dotnet-tools.json</c>; the lock files of the solution and
    /// of every publish profile, with <c>dotnet restore --force-evaluate</c>; and last the pin.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A package that does not match stops the move before a file of the repository changes, and so does a
    /// <c>Directory.Packages.props</c> that names neither the pinned version nor the new one. The pin is written last, so
    /// a move that stopped halfway is completed by running it again for the same version, and a completed move leaves
    /// every file as it is when it is repeated. A pin that already has the identity of the release is kept, with the
    /// evidence it records.
    /// </para>
    /// <para>
    /// The version is moved where the previous pin's version stands in <c>Directory.Packages.props</c>. Files that still
    /// name the previous version afterwards, and a <c>global.json</c> whose SDK pin differs from the library's at the
    /// released revision, are reported on <paramref name="error"/> and left as they are. Nothing is committed.
    /// </para>
    /// </remarks>
    /// <param name="request">The repository, the version, the pin, the feed, and whether to write.</param>
    /// <param name="release">The release assets of the forge repository whose <c>v&lt;version&gt;</c> release supplies the manifest and the packages.</param>
    /// <param name="output">Receives the list of changes.</param>
    /// <param name="error">Receives what the caller must look at.</param>
    /// <param name="ct">Cancels Git, the downloads, and the restores.</param>
    /// <exception cref="InvalidOperationException">
    /// The repository has no single solution or project to restore, a name that <c>dotnet</c> would read as an option, or
    /// central package versions that name neither the pinned version nor the new one, or Git or a restore failed.
    /// </exception>
    /// <exception cref="InvalidDataException">The release manifest is not valid or of another version, or a package does not match it.</exception>
    /// <exception cref="HttpRequestException">A download failed.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task Adopt(CandidateAdoptionRequest request, IReleaseAssets release, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var services = new CandidateStagingServices(_machine.RunGit, _createHttpHandler, DownloadTimeProvider ?? _machine.TimeProvider, Limits, _userAgent);
        await CandidateAdoption.Run(request, release, _machine, services, output, error, ct).ConfigureAwait(false);
    }
}
