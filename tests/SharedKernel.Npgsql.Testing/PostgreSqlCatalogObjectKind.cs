namespace SharedKernel.Npgsql.Testing;

/// <summary>The kinds of PostgreSQL catalog object that a <see cref="PostgreSqlCatalogSnapshot"/> captures, in report order.</summary>
public enum PostgreSqlCatalogObjectKind
{
    /// <summary>A schema, from <c>pg_namespace</c>.</summary>
    Schema,

    /// <summary>An ordinary or partitioned table, from <c>pg_class</c>.</summary>
    Table,

    /// <summary>A column of a table, with its position, type, nullability, default, identity, generation, and collation.</summary>
    Column,

    /// <summary>A primary key, foreign key, unique, check, or exclusion constraint of a table; never a NOT NULL constraint.</summary>
    Constraint,

    /// <summary>An index of a table, as <c>pg_get_indexdef</c> writes it.</summary>
    Index,

    /// <summary>A user trigger of a table, with its enabled state and its function.</summary>
    Trigger,

    /// <summary>A view or materialized view, as <c>pg_get_viewdef</c> writes it.</summary>
    View,

    /// <summary>A sequence, with its type, bounds, increment, and cycle option.</summary>
    Sequence,

    /// <summary>A function or procedure that no extension owns, as <c>pg_get_functiondef</c> writes it.</summary>
    Function,
}
