using System.Diagnostics.CodeAnalysis;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Delivers declared values of a decrypted document into private files of the home directory. It never decrypts anything, never removes a
/// file, and reports only which files change. A value is never in an argument, a variable, a message, or the receipt.
/// </summary>
public sealed class PrivateFilesStep : IConvergenceStep
{
    private readonly PrivateFilesDeclaration _declaration;
    private readonly PrivateContent _content;
    private readonly string _home;
    private readonly string? _revision;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The files.</param>
    /// <param name="document">The decrypted document. The caller disposes it after the step.</param>
    /// <param name="home">The absolute home directory. On Linux no part of its path may be a symbolic link.</param>
    /// <param name="revision">
    /// What names this version of the document in the receipt, such as the digest of the encrypted file, or <see langword="null"/> to
    /// record nothing. It is not protected, so it must not depend on the decrypted text alone.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="declaration"/> or <paramref name="revision"/> is invalid, or <paramref name="home"/> is not absolute.
    /// </exception>
    public PrivateFilesStep(PrivateFilesDeclaration declaration, PrivateDocument document, string home, string? revision = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _home = Validate(declaration, home, revision);
        _declaration = declaration;
        _content = new PrivateContent(document, _home);
        _revision = revision;
    }

    /// <inheritdoc />
    public string Name => "private-files";

    /// <summary>Gets what creates and checks private files, or <see langword="null"/> to use the permissions of Unix.</summary>
    internal EngineFileAccess? Access { get; init; } = OperatingSystem.IsWindows() ? EngineFileAccess.Current() : null;

    /// <summary>
    /// Reports whether the last delivery was of this revision and this declaration, and nothing changed its files since. It needs no
    /// decrypted document, so a caller can skip the decryption.
    /// </summary>
    /// <param name="declaration">The files.</param>
    /// <param name="home">The absolute home directory.</param>
    /// <param name="revision">The revision of the document.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether a delivery would change nothing.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is invalid.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">Another account can change a directory on the way.</exception>
    public static async Task<bool> IsDelivered(PrivateFilesDeclaration declaration, string home, string revision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(revision);
        var directory = Validate(declaration, home, revision);
        var receipt = await HomeWrite.Observe(Descent(directory, declaration.Receipt), cancellationToken).ConfigureAwait(false);
        return IsTrusted(receipt) && PrivateReceipt.IsCurrent(receipt.Content.Span, declaration, directory, revision);
    }

    /// <summary>Reports whether there is a receipt that no other account can write. A delivery replaces any other one.</summary>
    private static bool IsTrusted([NotNullWhen(true)] InstalledFile? receipt) =>
        receipt is not null && (receipt.Mode.GetValueOrDefault() & HomeFileModes.WritableByOthers) == 0;

    /// <summary>Reports whether the receipt lists a file, and the file that was read is still the one that the delivery left.</summary>
    /// <param name="declaration">The files, which are valid.</param>
    /// <param name="home">The absolute home directory.</param>
    /// <param name="target">The path of the file.</param>
    /// <param name="file">The file as it was read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="IOException">The receipt cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The receipt is no regular file of the account, or another account can change a directory on the way.</exception>
    internal static async Task<bool> IsUnchanged(
        PrivateFilesDeclaration declaration, string home, string target, InstalledFile file, CancellationToken cancellationToken)
    {
        var receipt = await HomeWrite.Observe(Descent(home, declaration.Receipt), cancellationToken).ConfigureAwait(false);
        return IsTrusted(receipt) && PrivateReceipt.Lists(receipt.Content.Span, target, file);
    }

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        List<PlannedChange> changes = [];
        foreach (var target in _declaration.Targets)
        {
            try
            {
                if (await Plan(target, installed => Render(target, installed), cancellationToken).ConfigureAwait(false) is { } change)
                {
                    changes.Add(change);
                }
            }
            catch (Exception exception) when (StepGuard.IsHostFailure(exception))
            {
                throw new InvalidOperationException($"{target}: {exception.Message}", exception);
            }
        }

        if (_revision is not null && (changes.Count != 0 || !await IsDelivered(_declaration, _home, _revision, cancellationToken).ConfigureAwait(false)))
        {
            changes.Add(StepGuard.Change($"record the delivery in {_declaration.Receipt}", ChangePrivilege.Unprivileged, async stop => await Record(_revision, stop).ConfigureAwait(false)));
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    /// <summary>Requires a usable value of the document for every target, without looking at a target or changing one.</summary>
    /// <exception cref="InvalidOperationException">The document has no usable value for a target. The message names the target and never quotes a value.</exception>
    internal void RequireValues()
    {
        foreach (var target in _declaration.Targets)
        {
            try
            {
                _ = Render(target, installed: null);
            }
            catch (InvalidOperationException exception)
            {
                throw new InvalidOperationException($"{target}: {exception.Message}", exception);
            }
        }
    }

    private ReadOnlyMemory<byte> Render(string target, ReadOnlyMemory<byte>? installed) =>
        _content.Render([.. _declaration.Files.Where(file => file.Target == target)], installed);

    private static HomeDescent Descent(string home, string target) => new(home, RepositoryPath.Parse(target), AllowsGroupWrite: false);

    private static string Validate(PrivateFilesDeclaration declaration, string home, string? revision)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(DeclarationRules.RevisionProblem(revision), nameof(revision));
        return HomeDescent.Normalize(home);
    }

    private async Task<PlannedChange?> Plan(string target, Func<ReadOnlyMemory<byte>?, ReadOnlyMemory<byte>> render, CancellationToken cancellationToken)
    {
        var descent = Descent(_home, target);
        if (Access is { } access)
        {
            PrivateWrite write = new(access, descent);
            var present = await write.Observe(cancellationToken).ConfigureAwait(false);
            return write.Plan(present, render(present?.Content));
        }

        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        return new HomeWrite(descent, installed, render(installed?.Content), HomeFileAccess.OwnerOnly).Plan();
    }

    /// <summary>Writes the receipt after the files. A run that stopped before leaves the former receipt, which then names other files.</summary>
    private async Task Record(string revision, CancellationToken cancellationToken)
    {
        var receipt = PrivateReceipt.Of(_declaration, _home, revision, _content.Keyed(_declaration.Files)) ?? throw new InvalidOperationException("A delivered file is missing or not private. Run the command again.");
        await OwnerOnlyWrite.Write(Descent(_home, _declaration.Receipt), Access, receipt.ToBytes(), cancellationToken).ConfigureAwait(false);
    }
}
