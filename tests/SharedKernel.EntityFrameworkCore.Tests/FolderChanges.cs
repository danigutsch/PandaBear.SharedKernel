using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Stores and changes folders for the record version tests.</summary>
internal static class FolderChanges
{
    /// <summary>Stores a folder that has every kind of part.</summary>
    /// <param name="context">The context, which the caller does not use again.</param>
    /// <param name="ct">Cancels the save.</param>
    /// <returns>The key of the folder.</returns>
    internal static async Task<Guid> Seed(RecordVersionDbContext context, CancellationToken ct)
    {
        var folder = new RecordVersionDbContext.Folder
        {
            Labels = { new RecordVersionDbContext.Label() },
            Pages = { new RecordVersionDbContext.Page { Notes = { new RecordVersionDbContext.Note() } } },
            Attachments = { new RecordVersionDbContext.Attachment() },
        };
        context.Add(folder);
        await context.SaveChangesAsync(ct);
        await context.DisposeAsync();
        return folder.Id;
    }

    /// <summary>Changes a loaded folder in one place.</summary>
    /// <param name="folder">The folder with its parts.</param>
    /// <param name="change">The place.</param>
    internal static void Apply(this RecordVersionDbContext.Folder folder, FolderChange change)
    {
        switch (change)
        {
            case FolderChange.Root:
                folder.Title = "changed";
                break;
            case FolderChange.ComplexProperty:
                folder.Place = new RecordVersionDbContext.Place("there");
                break;
            case FolderChange.ComplexCollection:
                folder.Visits.Add(new RecordVersionDbContext.Place("there"));
                break;
            case FolderChange.OwnedInSameTable:
                folder.Cover.Color = "red";
                break;
            case FolderChange.OwnedInOtherTable:
                folder.Labels[0].Weight++;
                break;
            case FolderChange.Part:
                folder.Pages[0].Text = "changed";
                break;
            case FolderChange.NestedPart:
                folder.Pages[0].Notes[0].Text = "changed";
                break;
            case FolderChange.DeclaredPart:
                folder.Attachments[0].Name = "changed";
                break;
            case FolderChange.AddedPart:
                folder.Pages.Add(new RecordVersionDbContext.Page());
                break;
            case FolderChange.DeletedPart:
                folder.Pages.RemoveAt(0);
                break;
            default:
                folder.Title = "changed";
                folder.Labels[0].Weight++;
                folder.Pages[0].Text = "changed";
                folder.Pages[0].Notes[0].Text = "changed";
                break;
        }
    }

    /// <summary>Reads the stored version of a folder.</summary>
    /// <param name="context">The context.</param>
    /// <param name="id">The key of the folder.</param>
    /// <param name="ct">Cancels the query.</param>
    /// <returns>The version.</returns>
    internal static async Task<long> ReadVersion(this RecordVersionDbContext context, Guid id, CancellationToken ct) =>
        await context.Folders.Where(folder => folder.Id == id).Select(folder => folder.Version).SingleAsync(ct);
}
