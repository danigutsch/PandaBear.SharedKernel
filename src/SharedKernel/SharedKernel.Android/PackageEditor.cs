namespace SharedKernel.Android;

/// <summary>Decides what is pending for a package and changes it. The receipt gets an entry before the phone changes, so a lost answer can still be undone.</summary>
internal sealed class PackageEditor(UserPackages packages, PackageReceipt receipt)
{
    /// <summary>Reports whether the action has something to do for a package.</summary>
    /// <exception cref="InvalidOperationException">Someone else changed the package since the receipt was written.</exception>
    public async Task<bool> IsPending(PackageAction action, string package, CancellationToken cancellationToken)
    {
        var owned = receipt.Changes.GetValueOrDefault(package);
        return (action != PackageAction.Undo || owned is not null)
            && IsPending(action, await packages.Observe(package, cancellationToken).ConfigureAwait(false), owned);
    }

    /// <summary>Changes a package when it is still pending, and reports whether it was.</summary>
    public async Task<bool> Apply(PackageAction action, string package, CancellationToken cancellationToken)
    {
        var state = await packages.Observe(package, cancellationToken).ConfigureAwait(false);
        var owned = receipt.Changes.GetValueOrDefault(package);
        if ((action == PackageAction.Undo && owned is null) || !IsPending(action, state, owned))
        {
            return false;
        }

        if (action == PackageAction.Undo)
        {
            await Undo(package, state, owned!, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await Suppress(action, package, state, owned, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private static bool IsPending(PackageAction action, PackageState state, PackageChange? owned)
    {
        var isExpected = owned is null || (state.IsSystem && (action == PackageAction.Undo ? CanUndo(state, owned) : CanSuppress(state, owned)));
        return isExpected
            ? action == PackageAction.Undo || state.IsActive
            : throw new InvalidOperationException("The package is not in the state that the receipt describes.");
    }

    private static bool CanUndo(PackageState state, PackageChange owned) =>
        (state.IsActive && state.Mode == owned.OriginalMode)
        || owned.Operation switch
        {
            PackageChange.Disable => state is { IsInstalled: true, Mode: PackageState.DisabledByUser },
            PackageChange.Remove => !state.IsInstalled,
            _ => !state.IsInstalled || state is { IsEnabled: true, Mode: 0 or 1 },
        };

    private static bool CanSuppress(PackageState state, PackageChange owned) =>
        owned.Operation != PackageChange.Restoring && (!state.IsActive || state.Mode == owned.OriginalMode);

    private async Task Suppress(PackageAction action, string package, PackageState state, PackageChange? owned, CancellationToken cancellationToken)
    {
        var operation = action == PackageAction.Disable || owned?.Operation == PackageChange.Disable ? PackageChange.Disable : PackageChange.Remove;
        PackageChange intent = new(owned?.OriginalMode ?? state.Mode, operation);
        if (owned != intent)
        {
            await receipt.Record(package, intent, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            if (operation == PackageChange.Disable || await RemoveOrPrepareDisable(package, state, intent, isNew: owned is null, cancellationToken).ConfigureAwait(false))
            {
                await Disable(package, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (IOException)
        {
            // WHY: A refusal that changed nothing must leave no undo entry, but a lost answer must keep it.
            if (owned is null && await packages.Observe(package, cancellationToken).ConfigureAwait(false) == state)
            {
                await receipt.Record(package, change: null, cancellationToken).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>Removes a package. Returns whether Android protects it, after the receipt says that it will be disabled instead.</summary>
    private async Task<bool> RemoveOrPrepareDisable(string package, PackageState before, PackageChange intent, bool isNew, CancellationToken cancellationToken)
    {
        var removal = await packages.Remove(package, cancellationToken).ConfigureAwait(false);
        var after = await packages.Observe(package, cancellationToken).ConfigureAwait(false);
        if (removal == PackageRemoval.Protected)
        {
            if (after != before)
            {
                throw new IOException("The package changed although Android refused to remove it.");
            }

            await receipt.Record(package, intent with { Operation = PackageChange.Disable }, cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (after.IsInstalled || !after.IsSystem)
        {
            throw new IOException("The package is still installed.");
        }

        if (removal == PackageRemoval.AlreadyAbsent && isNew)
        {
            // WHY: Someone else removed it at the same time, so an undo must not bring it back.
            await receipt.Record(package, change: null, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private async Task Disable(string package, CancellationToken cancellationToken)
    {
        await packages.Disable(package, cancellationToken).ConfigureAwait(false);
        if (await packages.Observe(package, cancellationToken).ConfigureAwait(false) is not { IsInstalled: true, IsEnabled: false, Mode: PackageState.DisabledByUser })
        {
            throw new IOException("The package is still enabled.");
        }
    }

    private async Task Undo(string package, PackageState state, PackageChange change, CancellationToken cancellationToken)
    {
        if (!state.IsInstalled)
        {
            if (change.Operation != PackageChange.Restoring)
            {
                await receipt.Record(package, change with { Operation = PackageChange.Restoring }, cancellationToken).ConfigureAwait(false);
            }

            await packages.Install(package, cancellationToken).ConfigureAwait(false);
            state = await packages.Observe(package, cancellationToken).ConfigureAwait(false);
            if (state is not { IsInstalled: true, IsEnabled: true, Mode: 0 or 1 })
            {
                throw new IOException("The package was not installed again.");
            }
        }

        if (state.Mode != change.OriginalMode)
        {
            await packages.SetMode(package, change.OriginalMode, cancellationToken).ConfigureAwait(false);
            state = await packages.Observe(package, cancellationToken).ConfigureAwait(false);
        }

        if (!state.IsActive || state.Mode != change.OriginalMode)
        {
            throw new IOException("The package did not return to its original state.");
        }

        await receipt.Record(package, change: null, cancellationToken).ConfigureAwait(false);
    }
}
