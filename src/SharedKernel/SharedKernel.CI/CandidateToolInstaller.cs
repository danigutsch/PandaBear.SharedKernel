using SharedKernel.InputNormalization;
using SharedKernel.Versioning;

namespace SharedKernel.CI;

/// <summary>Installs the tools of a .NET tool manifest from the verified packages of a pinned candidate.</summary>
public sealed class CandidateToolInstaller
{
    /// <summary>The only source is the directory of the run, so neither the account nor the machine can add another one.</summary>
    private const string NuGetConfiguration =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="candidate" value="feed" />
          </packageSources>
          <fallbackPackageFolders>
            <clear />
          </fallbackPackageFolders>
        </configuration>

        """;

    private readonly CiMachine _machine;
    private readonly CandidateStager _stager;

    /// <summary>Creates the installer.</summary>
    /// <param name="machine">Runs <c>dotnet tool</c>.</param>
    /// <param name="stager">Stages the packages of the pin.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public CandidateToolInstaller(CiMachine machine, CandidateStager stager)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(stager);
        _machine = machine;
        _stager = stager;
    }

    /// <summary>
    /// Compares each selected tool with the pin: its version, its commands, and the hash of its stored package. With
    /// <see cref="CandidateToolRequest.Force"/> it then stages the packages as <see cref="CandidateStager"/> does and installs,
    /// updates, downgrades, or repairs each tool that differs.
    /// </summary>
    /// <remarks>
    /// Each tool package is copied from the feed into a directory of the run and verified there against its pinned SHA-256
    /// hash. <c>dotnet tool update</c> has that directory as its only source and a package cache of its own, so a changed
    /// feed, another source, or an older build in the cache of the account is never installed. When every tool is current,
    /// nothing is staged and no request is sent. A tool that fails does not stop the ones after it. An installation that is
    /// interrupted can leave its tool incomplete or absent, which the next run repairs.
    /// </remarks>
    /// <param name="request">The pin, the manifest, the selected tools, where they go, and whether to install them.</param>
    /// <param name="release">The release assets that supply the packages, or <see langword="null"/> to copy them from <see cref="CandidateStagingRequest.Feed"/>.</param>
    /// <param name="output">Receives one line for each tool, and the result of the staging.</param>
    /// <param name="error">Receives the note about a release archive that could not be downloaded.</param>
    /// <param name="ct">Cancels the downloads and the installation. Tools that the run has finished stay.</param>
    /// <returns><see langword="true"/> when every selected tool is the pinned one, and <see langword="false"/> when a plan has a pending change.</returns>
    /// <exception cref="InvalidOperationException">
    /// A selected tool is not in the manifest or the pin, its manifest version is not the pinned one, or <c>dotnet</c> is missing or failed.
    /// </exception>
    /// <exception cref="InvalidDataException">The pin or the manifest is not valid, or a package does not match the pin.</exception>
    /// <exception cref="HttpRequestException">A download failed.</exception>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<bool> Install(CandidateToolRequest request, IReleaseAssets? release, TextWriter output, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        var source = "The pin " + request.Staging.Pin;
        var pin = CandidatePin.Parse(await BoundedFile.Read(request.Staging.Pin, CandidatePin.MaxBytes, source, ct).ConfigureAwait(false), source);
        var tools = await CandidateToolSelection.Read(request, pin, ct).ConfigureAwait(false);
        var directory = new ToolDirectory(_machine, request.Staging.Root, request.ToolPath);
        var installed = await directory.List(ct).ConfigureAwait(false);
        List<PendingTool> pending = [];
        foreach (var (id, package) in tools)
        {
            var (present, sha256) = (installed.GetValueOrDefault(id), pin.PackageSha256[package]);
            if (await IsCurrent(directory, id, present, pin.PackageVersion, sha256, ct).ConfigureAwait(false))
            {
                await Write(output, $"{id}: {pin.PackageVersion} is current").ConfigureAwait(false);
                continue;
            }

            pending.Add(new PendingTool(id, package, sha256, present));
            if (!request.Force)
            {
                await Write(output, $"{id}: would {Change(present, pin.PackageVersion, "install", "repair", "update")}").ConfigureAwait(false);
            }
        }

        if (pending.Count == 0 || !request.Force)
        {
            return pending.Count == 0;
        }

        await _stager.Stage(request.Staging, release, output, error, ct).ConfigureAwait(false);
        using var scratch = StagingScratch.Create(request.Staging.Output);
        var configuration = await CreateSource(scratch.FullPath, request.Staging.Output, pending, ct).ConfigureAwait(false);
        List<string> failures = [];
        foreach (var tool in pending)
        {
            try
            {
                await Apply(directory, tool, pin.PackageVersion, configuration, ct).ConfigureAwait(false);
                await Write(output, $"{tool.Id}: {Change(tool.Present, pin.PackageVersion, "installed", "repaired", "updated")}").ConfigureAwait(false);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested && exception is InvalidOperationException or InvalidDataException or TimeoutException)
            {
                failures.Add($"{tool.Id}: {exception.Message}");
            }
        }

        return failures.Count == 0 ? true : throw new InvalidOperationException(string.Join('\n', failures));
    }

    private static async Task<bool> IsCurrent(ToolDirectory directory, string id, InstalledTool? present, string version, string sha256, CancellationToken ct) =>
        present is not null && Same(present.Version, version) && await directory.IsIntact(id, present, sha256, ct).ConfigureAwait(false);

    /// <summary>Copies the packages of the pending tools into <paramref name="scratch"/>, verifies the copies, and returns a NuGet configuration that names only them.</summary>
    /// <exception cref="InvalidDataException">A package does not match the pin.</exception>
    private static async Task<string> CreateSource(string scratch, string staged, List<PendingTool> pending, CancellationToken ct)
    {
        var feed = Directory.CreateDirectory(Path.Combine(scratch, "feed")).FullName;
        foreach (var tool in pending)
        {
            var copy = Path.Combine(feed, tool.Package);
            File.Copy(Path.Combine(staged, tool.Package), copy);
            if (!string.Equals(await CandidateManifest.HashPackage(copy, ct).ConfigureAwait(false), tool.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{tool.Package} does not match its pinned SHA-256 hash.");
            }
        }

        var configuration = Path.Combine(scratch, "NuGet.Config");
        await File.WriteAllTextAsync(configuration, NuGetConfiguration, ct).ConfigureAwait(false);
        return configuration;
    }

    /// <summary>Installs one tool and checks that it is then the pinned one.</summary>
    /// <exception cref="InvalidOperationException"><c>dotnet</c> failed or did not install the tool.</exception>
    private static async Task Apply(ToolDirectory directory, PendingTool tool, string version, string configuration, CancellationToken ct)
    {
        if (Same(tool.Present?.Version, version))
        {
            // WHY: An update to the version that is present does nothing.
            await directory.Uninstall(tool.Id, ct).ConfigureAwait(false);
        }

        await directory.Update(tool.Id, version, configuration, Path.Combine(Path.GetDirectoryName(configuration)!, "packages"), ct).ConfigureAwait(false);
        var installed = await directory.List(ct).ConfigureAwait(false);
        if (!await IsCurrent(directory, tool.Id, installed.GetValueOrDefault(tool.Id), version, tool.Sha256, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"dotnet reported success, but {tool.Id} {version} is not complete in the tool directory.");
        }
    }

    private static string Change(InstalledTool? present, string pinned, string install, string repair, string update) =>
        present is null ? $"{install} {pinned}"
        : Same(present.Version, pinned) ? $"{repair} {pinned}, which {(repair == "repair" ? "is" : "was")} incomplete or another build"
        : $"{update} {present.Version} to {pinned}";

    private static bool Same(string? version, string pinned) => string.Equals(version, pinned, StringComparison.OrdinalIgnoreCase);

    private static async Task Write(TextWriter output, string line) =>
        await output.WriteLineAsync(ControlCharacters.Escape(line).AsMemory(), CancellationToken.None).ConfigureAwait(false);

    /// <param name="Id">The package ID as the manifest spells it.</param>
    /// <param name="Package">The package file that the pin names.</param>
    /// <param name="Sha256">The pinned hash of the package.</param>
    /// <param name="Present">The installed tool, or <see langword="null"/> without one.</param>
    private sealed record PendingTool(string Id, string Package, string Sha256, InstalledTool? Present);
}
