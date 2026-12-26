namespace SharedKernel.Workstation;

/// <summary>Where the include that clears earlier helpers of the managed address stands. The managed helper is always the last include.</summary>
internal enum GitHelperPlacement
{
    /// <summary>A helper of the user serves the whole address, so the configuration does not include the managed one.</summary>
    None,

    /// <summary>After the settings of the user, none of which names a helper.</summary>
    AfterUser,

    /// <summary>Before the settings of the user, so it clears none of their helpers.</summary>
    BeforeUser,
}
