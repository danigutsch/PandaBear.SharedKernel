namespace SharedKernel.Repositories;

/// <summary>How serious a result of a scanner is, as SARIF 2.1.0 names it.</summary>
public enum SarifLevel
{
    /// <summary>The result is not a problem, such as a check that passed.</summary>
    None,

    /// <summary>A minor problem or a remark.</summary>
    Note,

    /// <summary>A problem. It is also the level of a result that names none.</summary>
    Warning,

    /// <summary>A serious problem.</summary>
    Error,
}
