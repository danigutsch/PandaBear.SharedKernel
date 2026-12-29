using System.Globalization;
using System.Runtime.Versioning;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes <c>.ssh/authorized_keys</c> of the account hold declared public keys, and keeps every entry that it does not manage. The file is
/// complete at every moment. An interrupted run is finished by the next one, and a change of another program is never overwritten.
/// </summary>
public sealed class AuthorizedKeysStep : IConvergenceStep
{
    private readonly AuthorizedKeysDeclaration _declaration;
    private readonly InboundKeys _keys;
    private readonly AuthorizedKeysText _text;
    private readonly HomeDescent _descent;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The marker and the recovery directory.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="device">The device whose home directory it is. The keys must be for the same one.</param>
    /// <param name="home">The absolute home directory of the account. No part of its path may be a symbolic link.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is invalid, or the keys are for another device. The message quotes no key.</exception>
    public AuthorizedKeysStep(AuthorizedKeysDeclaration declaration, InboundKeys keys, string device, string home)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(device);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(keys.Problem, nameof(keys));
        DeclarationRules.ThrowIfInvalid(keys.Device == device ? null : "The keys are for another device than the selected one.", nameof(device));
        _declaration = declaration;
        _keys = keys;
        _text = new AuthorizedKeysText(declaration.Marker, keys);
        _descent = new HomeDescent(HomeDescent.Normalize(home), RepositoryPath.Parse($".ssh/{AuthorizedKeysText.FileName}"), AllowsGroupWrite: false);
    }

    /// <inheritdoc />
    public string Name => "authorized-keys";

    /// <summary>Gets what exchanges two names, or returns <see langword="false"/> when the file system cannot.</summary>
    internal Func<string, string, bool> Exchange { get; init; } = AtomicExchange.TryExchange;

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        OperatingSystem.IsLinux()
            ? await ObserveLinux(cancellationToken).ConfigureAwait(false)
            : throw new InvalidOperationException("The publication of authorized keys needs Linux.")).ConfigureAwait(false);

    [SupportedOSPlatform("linux")]
    private static async Task<InstalledFile?> Read(
        LinuxHeldDirectory ssh, Func<string, CancellationToken, Task<InstalledFile?>> read, CancellationToken cancellationToken)
    {
        var file = await read(ssh.PathOf(AuthorizedKeysText.FileName), cancellationToken).ConfigureAwait(false);
        return file?.SharedMode is { } mode && (mode & HomeFileModes.WritableByOthers) != 0
            ? throw new InvalidOperationException($"Other accounts can write to .ssh/{AuthorizedKeysText.FileName}. Check its entries, and limit it to its owner first.")
            : file;
    }

    [SupportedOSPlatform("linux")]
    private async Task<StepObservation> ObserveLinux(CancellationToken cancellationToken)
    {
        using var home = LinuxHomeDescent.OpenHome(_descent, isLocked: false);
        using var ssh = home.OpenChild(".ssh");
        if (ssh is null)
        {
            return Change("create", null, others: 0);
        }

        var status = ssh.ReadStatus();
        _descent.Require(status, ".ssh");
        using var journal = KeyJournal.Open(ssh, _declaration.Recovery, _keys.Device, create: false);
        var isInterrupted = journal is not null && await journal.IsInterrupted(cancellationToken).ConfigureAwait(false);
        var installed = await Read(ssh, InstalledFile.Read, cancellationToken).ConfigureAwait(false);
        var (content, others) = _text.Merge(installed?.Content);
        return this switch
        {
            _ when isInterrupted || installed?.Leftover is not null => Change("finish an interrupted change of", installed, others),
            _ when installed is null => Change("create", installed, others),
            _ when !installed.Content.Span.SequenceEqual(content.Span) => Change("update", installed, others),
            _ when installed.Mode != HomeFileModes.OwnerOnly || status.Mode != HomeFileModes.OwnerOnlyDirectory => Change("correct the permissions of .ssh and", installed, others),
            _ => StepObservation.Satisfied(),
        };
    }

    [SupportedOSPlatform("linux")]
    private StepObservation Change(string verb, InstalledFile? observed, int others) => StepObservation.Changes(
    [
        StepGuard.Change(
            string.Create(CultureInfo.InvariantCulture, $"{verb} .ssh/{AuthorizedKeysText.FileName} with {_keys.AuthorizedKeys.Count} declared and {others} other entries"),
            ChangePrivilege.Unprivileged,
            async cancellationToken => await Apply(observed, cancellationToken).ConfigureAwait(false)),
    ]);

    [SupportedOSPlatform("linux")]
    private async Task Apply(InstalledFile? observed, CancellationToken cancellationToken)
    {
        using var home = LinuxHomeDescent.OpenHome(_descent, isLocked: true);
        using var ssh = home.OpenOrCreateChild(".ssh", HomeFileModes.OwnerOnlyDirectory);
        _descent.Require(ssh.ReadStatus(), ".ssh");
        using (var interrupted = KeyJournal.Open(ssh, _declaration.Recovery, _keys.Device, create: false))
        {
            if (interrupted is not null)
            {
                await interrupted.Recover(cancellationToken).ConfigureAwait(false);
            }
        }

        var current = await Read(ssh, InstalledFile.ReadAndTidy, cancellationToken).ConfigureAwait(false);
        if (!InstalledFile.AreSame(current, observed) || current?.Inode != observed?.Inode)
        {
            throw Changed();
        }

        File.SetUnixFileMode(ssh.AnchorPath, HomeFileModes.OwnerOnlyDirectory);
        var (content, _) = _text.Merge(current?.Content);
        if (current is null)
        {
            if (!SecureFile.TryCreate(ssh.PathOf(AuthorizedKeysText.FileName), content.Span, cancellationToken))
            {
                throw Changed();
            }
        }
        else if (current.Mode != HomeFileModes.OwnerOnly || !current.Content.Span.SequenceEqual(content.Span))
        {
            using var journal = KeyJournal.Open(ssh, _declaration.Recovery, _keys.Device, create: true)!;
            await journal.Replace(current, content, Exchange, cancellationToken).ConfigureAwait(false);
        }

        if (!ssh.IsAt(home.PathOf(".ssh")) || !home.IsAt(_descent.Home))
        {
            throw new InvalidOperationException("The home directory or .ssh was moved during the change. Check both places.");
        }
    }

    private static InvalidOperationException Changed() =>
        new($".ssh/{AuthorizedKeysText.FileName} changed after it was read, and was kept. Run the command again.");
}
