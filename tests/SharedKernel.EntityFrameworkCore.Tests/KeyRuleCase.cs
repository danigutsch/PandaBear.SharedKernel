namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>How the row that repeats a key is mapped.</summary>
public enum KeyRuleCase
{
    /// <summary>One entity type in its own table.</summary>
    OwnTable,

    /// <summary>The same table name and key name as <see cref="OwnTable"/>, in another schema.</summary>
    SameTableNameInAnotherSchema,

    /// <summary>The same table name and key name as <see cref="OwnTable"/>, in the default schema and without a rule.</summary>
    SameTableNameWithoutRule,

    /// <summary>Two entity types split over one table, with the rule on the second one only.</summary>
    SplitTable,

    /// <summary>A derived type in the table of its base type, with the rule on the key of the base type.</summary>
    DerivedTypeInBaseTable,

    /// <summary>A derived type with a table per type, with the rule on the key of the base type.</summary>
    TablePerType,

    /// <summary>A derived type with a table per concrete type, with the rule on the key of the base type.</summary>
    TablePerConcreteType,

    /// <summary>A repeated alternate key under another primary key.</summary>
    AlternateKey,
}
