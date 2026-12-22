using SharedKernel.Results;

namespace SharedKernel.Blazor.Tests;

/// <summary>Builds <see cref="EditSession{TKey, TForm, TRecord}"/> instances and callbacks for tests.</summary>
internal static class EditSessionFixtures
{
    /// <summary>Creates a session over the name field with the prefix and noun <c>item</c>.</summary>
    /// <returns>The session; the caller disposes it.</returns>
    public static EditSession<Guid, EditSessionForm, EditSessionRecord> Create() => new(["Name"], "item", "item");

    /// <summary>Copies the name of the record into the form.</summary>
    /// <param name="form">The form.</param>
    /// <param name="record">The record.</param>
    public static void Fill(EditSessionForm form, EditSessionRecord record) => form.Name = record.Name;

    /// <summary>Creates a load that finds a record.</summary>
    /// <param name="name">The name of the record.</param>
    /// <param name="version">The version of the record.</param>
    /// <returns>The load.</returns>
    public static Func<Guid, ValueTask<Result<EditSessionRecord>>> Loads(string name = "x", int version = 1) =>
        _ => ValueTask.FromResult(Result.Ok(new EditSessionRecord(name, version)));

    /// <summary>Loads no record: the answer is not found.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The not found result.</returns>
    public static ValueTask<Result<EditSessionRecord>> FindsNothing(Guid key) =>
        ValueTask.FromResult(Result.NotFound<EditSessionRecord>("gone"));
}
