namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>The places in which a folder record can change.</summary>
public enum FolderChange
{
    /// <summary>A column of the folder.</summary>
    Root,

    /// <summary>A complex property of the folder.</summary>
    ComplexProperty,

    /// <summary>A list of complex values of the folder.</summary>
    ComplexCollection,

    /// <summary>An owned entity in the table of the folder.</summary>
    OwnedInSameTable,

    /// <summary>An owned entity in another table.</summary>
    OwnedInOtherTable,

    /// <summary>A part with a required foreign key.</summary>
    Part,

    /// <summary>A part of a part.</summary>
    NestedPart,

    /// <summary>A part with an optional foreign key that the model declares as one.</summary>
    DeclaredPart,

    /// <summary>A part that is added.</summary>
    AddedPart,

    /// <summary>A part that is deleted.</summary>
    DeletedPart,

    /// <summary>Several parts in one save.</summary>
    Several,
}
