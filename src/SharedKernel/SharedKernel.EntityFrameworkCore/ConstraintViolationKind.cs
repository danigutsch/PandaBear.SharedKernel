namespace SharedKernel.EntityFrameworkCore;

/// <summary>The kinds of constraint whose violation a provider reports.</summary>
public enum ConstraintViolationKind
{
    /// <summary>A primary key, an alternate key or a unique index: the save stored a value that another row has.</summary>
    Unique,

    /// <summary>A foreign key: the save referenced a row that does not exist, or deleted a row that another one references.</summary>
    ForeignKey,
}
