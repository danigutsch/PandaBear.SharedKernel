using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Recognizes a foreign-key violation that means that a versioned record changed since it was read.</summary>
internal static class LostReference
{
    /// <summary>
    /// Returns whether the violated foreign key references a versioned record or a part of one: another save deleted the row that this one
    /// references, or referenced the row that this one deletes.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="violation">The provider's report.</param>
    /// <returns><see langword="true"/> for a foreign key to a versioned record.</returns>
    public static bool IsToRecord(IModel model, ConstraintViolation violation)
    {
        var records = RecordVersionModel.Of(model);
        return violation.Kind is ConstraintViolationKind.ForeignKey
            && ViolatedTables.Find(model, violation)
                .SelectMany(static table => table.ForeignKeyConstraints)
                .Where(constraint => ViolatedTables.AreSame(constraint.Name, violation.ConstraintName))
                .SelectMany(static constraint => constraint.MappedForeignKeys)
                .Any(foreignKey => records.IsVersioned(foreignKey.PrincipalEntityType));
    }
}
