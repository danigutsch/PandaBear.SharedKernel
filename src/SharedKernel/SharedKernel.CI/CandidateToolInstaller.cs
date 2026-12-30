using System.Text.Json;
using SharedKernel.InputNormalization;
using SharedKernel.Versioning;

namespace SharedKernel.CI;

/// <summary>Installs the tools of a .NET tool manifest from the verified packages of a pinned candidate.</summary>
public sealed class CandidateToolInstaller
{
    private const string ToolPrefix = "PandaBear.SharedKernel.";
    private const int MaxManifestBytes = 1024 * 1024;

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

    private static readonly JsonDocumentOptions ManifestOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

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
        var tools = await Select(request, pin, ct).ConfigureAwait(false);
        var directory = new ToolDirectory(_machine, request.Staging.Root, request.ToolPath);
        var installed = await directory.List(ct).ConfigureAwait(false);
        List<(string Id, string Package)> pending = [];
        foreach (var (id, package) in tools)
        {
            var present = installed.GetValueOrDefault(id);
            if (present is not null && Same(present.Version, pin.PackageVersion) && await directory.IsIntact(id, present, pin.PackageSha256[package], ct).ConfigureAwait(false))
            {
                await Write(output, $"{id}: {pin.PackageVersion} is current").ConfigureAwait(false);
                continue;
            }

            pending.Add((id, package));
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
        var feed = Directory.CreateDirectory(Path.Combine(scratch.FullPath, "feed")).FullName;
        foreach (var (_, package) in pending)
        {
            var copy = Path.Combine(feed, package);
            File.Copy(Path.Combine(request.Staging.Output, package), copy);
            if (!string.Equals(await CandidateManifest.HashPackage(copy, ct).ConfigureAwait(false), pin.PackageSha256[package], StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{package} does not match its pinned SHA-256 hash.");
            }
        }

        var configuration = Path.Combine(scratch.FullPath, "NuGet.Config");
        await File.WriteAllTextAsync(configuration, NuGetConfiguration, ct).ConfigureAwait(false);
        List<string> failures = [];
        foreach (var (id, package) in pending)
        {
            var present = installed.GetValueOrDefault(id);
            try
            {
                if (Same(present?.Version, pin.PackageVersion))
                {
                    // WHY: An update to the version that is present does nothing.
                    await directory.Uninstall(id, ct).ConfigureAwait(false);
                }

                await directory.Update(id, pin.PackageVersion, configuration, Path.Combine(scratch.FullPath, "packages"), ct).ConfigureAwait(false);
                var changed = await directory.List(ct).ConfigureAwait(false);
                var result = changed.GetValueOrDefault(id);
                if (result is null || !Same(result.Version, pin.PackageVersion) || !await directory.IsIntact(id, result, pin.PackageSha256[package], ct).ConfigureAwait(false))
                {
                    throw new InvalidOperationException($"dotnet reported success, but {id} {pin.PackageVersion} is not complete in {request.ToolPath}.");
                }

                await Write(output, $"{id}: {Change(present, pin.PackageVersion, "installed", "repaired", "updated")}").ConfigureAwait(false);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested && exception is InvalidOperationException or InvalidDataException or TimeoutException)
            {
                failures.Add($"{id}: {exception.Message}");
            }
        }

        return failures.Count == 0 ? true : throw new InvalidOperationException(string.Join('\n', failures));
    }

    private static string Change(InstalledTool? present, string pinned, string install, string repair, string update) =>
        present is null ? $"{install} {pinned}"
        : Same(present.Version, pinned) ? $"{repair} {pinned}, which {(repair == "repair" ? "is" : "was")} incomplete or another build"
        : $"{update} {present.Version} to {pinned}";

    /// <summary>Returns the ID and the package file of each selected tool, in the order of the manifest.</summary>
    /// <exception cref="InvalidOperationException">A tool is missing in the manifest or the pin, or the two disagree on its version.</exception>
    private static async Task<List<(string Id, string Package)>> Select(CandidateToolRequest request, CandidatePin pin, CancellationToken ct)
    {
        var declared = await ReadManifest(request.Manifest, ct).ConfigureAwait(false);
        foreach (var tool in request.Tools)
        {
            if (!declared.ContainsKey(tool))
            {
                throw new InvalidOperationException($"{request.Manifest} does not declare the tool {ControlCharacters.Escape(tool)}.");
            }
        }

        List<(string Id, string Package)> tools = [];
        foreach (var (id, version) in declared)
        {
            if (request.Tools.Count == 0 ? !id.StartsWith(ToolPrefix, StringComparison.OrdinalIgnoreCase) : !request.Tools.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!Same(version, pin.PackageVersion))
            {
                throw new InvalidOperationException($"{request.Manifest} has {ControlCharacters.Escape(id)} {ControlCharacters.Escape(version)}, but the pin has {pin.PackageVersion}.");
            }

            var package = pin.PackageSha256.Keys.FirstOrDefault(name => string.Equals(name, $"{id}.{pin.PackageVersion}.nupkg", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"The pin {request.Staging.Pin} has no package of the tool {ControlCharacters.Escape(id)}.");
            tools.Add((id, package));
        }

        return tools.Count > 0 ? tools : throw new InvalidOperationException($"{request.Manifest} declares no tool whose package ID starts with {ToolPrefix}");
    }

    private static async Task<OrderedDictionary<string, string>> ReadManifest(string path, CancellationToken ct)
    {
        using var content = new MemoryStream(await BoundedFile.Read(path, MaxManifestBytes, "The tool manifest " + path, ct).ConfigureAwait(false));
        OrderedDictionary<string, string> tools = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = await JsonDocument.ParseAsync(content, ManifestOptions, ct).ConfigureAwait(false);
            foreach (var tool in document.RootElement.GetProperty("tools").EnumerateObject())
            {
                tools[tool.Name] = tool.Value.GetProperty("version").GetString() ?? throw new KeyNotFoundException("A version is null.");
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"{path} is not a valid tool manifest: {exception.Message}", exception);
        }

        return tools;
    }

    private static bool Same(string? version, string pinned) => string.Equals(version, pinned, StringComparison.OrdinalIgnoreCase);

    private static async Task Write(TextWriter output, string line) =>
        await output.WriteLineAsync(ControlCharacters.Escape(line).AsMemory(), CancellationToken.None).ConfigureAwait(false);
}
