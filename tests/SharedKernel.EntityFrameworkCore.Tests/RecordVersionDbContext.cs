using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A context with a versioned folder whose parts use every way in which an entity can belong to a record.</summary>
/// <param name="options">The options.</param>
internal sealed class RecordVersionDbContext(DbContextOptions<RecordVersionDbContext> options) : DbContext(options)
{
    /// <summary>Gets the folders.</summary>
    internal DbSet<Folder> Folders => Set<Folder>();

    /// <summary>Creates a context over an in-memory store.</summary>
    /// <param name="store">The store, which contexts of one test share.</param>
    /// <returns>The context.</returns>
    internal static RecordVersionDbContext Create(InMemoryDatabaseRoot store) =>
        new(new DbContextOptionsBuilder<RecordVersionDbContext>().UseInMemoryDatabase(nameof(RecordVersionDbContext), store).UseRecordVersions().Options);

    /// <summary>Creates a context over a PostgreSQL data source.</summary>
    /// <param name="dataSource">The data source.</param>
    /// <returns>The context.</returns>
    internal static RecordVersionDbContext Create(NpgsqlDataSource dataSource) =>
        new(new DbContextOptionsBuilder<RecordVersionDbContext>().UseNpgsql(dataSource).UseRecordVersions().Options);

    /// <summary>Creates a context over a PostgreSQL data source that does not raise the declared versions.</summary>
    /// <param name="dataSource">The data source.</param>
    /// <returns>The context.</returns>
    internal static RecordVersionDbContext CreateWithoutRecordVersions(NpgsqlDataSource dataSource) =>
        new(new DbContextOptionsBuilder<RecordVersionDbContext>().UseNpgsql(dataSource).Options);

    /// <summary>Loads a folder with all its parts.</summary>
    /// <param name="id">The key of the folder.</param>
    /// <param name="ct">Cancels the query.</param>
    /// <returns>The folder.</returns>
    internal async Task<Folder> Load(Guid id, CancellationToken ct) =>
        await Folders.Include(folder => folder.Pages).ThenInclude(page => page.Notes).Include(folder => folder.Attachments).SingleAsync(folder => folder.Id == id, ct);

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Folder>(folder =>
        {
            folder.Property(entity => entity.Id).ValueGeneratedNever();
            folder.Property(entity => entity.Version).IsRecordVersion();
            if (Database.IsInMemory())
            {
                // The in-memory provider stores complex properties and cannot read them.
                folder.Ignore(entity => entity.Place);
                folder.Ignore(entity => entity.Visits);
            }
            else
            {
                folder.ComplexProperty(entity => entity.Place);
                folder.ComplexCollection(entity => entity.Visits, static visits => visits.ToJson());
            }

            folder.OwnsOne(entity => entity.Cover);
            folder.OwnsMany(entity => entity.Labels, label =>
            {
                label.WithOwner().HasForeignKey("FolderId");
                label.HasKey("FolderId", nameof(Label.Name));
            });
            folder.HasOne<Shelf>().WithMany().HasForeignKey(entity => entity.ShelfId);
        });
        modelBuilder.Entity<Page>(page =>
        {
            page.Property(entity => entity.Id).ValueGeneratedNever();
            page.HasOne<Folder>().WithMany(folder => folder.Pages).HasForeignKey(entity => entity.FolderId);
        });
        modelBuilder.Entity<Note>(note =>
        {
            note.Property(entity => entity.Id).ValueGeneratedNever();
            note.HasOne<Page>().WithMany(page => page.Notes).HasForeignKey(entity => entity.PageId);
        });
        modelBuilder.Entity<Attachment>(attachment =>
        {
            attachment.Property(entity => entity.Id).ValueGeneratedNever();
            attachment.HasOne<Folder>().WithMany(folder => folder.Attachments).HasForeignKey(entity => entity.FolderId).RaisesRecordVersion();
        });
        modelBuilder.Entity<Bookmark>(bookmark =>
        {
            bookmark.Property(entity => entity.Id).ValueGeneratedNever();
            bookmark.HasOne<Folder>().WithMany().HasForeignKey(entity => entity.FolderId).OnDelete(DeleteBehavior.Restrict).RaisesRecordVersion(false);
        });
        modelBuilder.Entity<Summary>(summary =>
        {
            summary.HasKey(entity => entity.FolderId);
            summary.Property(entity => entity.FolderId).ValueGeneratedNever();
            summary.HasOne<Folder>().WithOne().HasForeignKey<Summary>(entity => entity.FolderId).RaisesRecordVersion(false);
        });
        modelBuilder.Entity<Remark>(remark =>
        {
            remark.Property(entity => entity.Id).ValueGeneratedNever();
            remark.HasOne<Folder>().WithMany().HasForeignKey(entity => entity.FolderId);
        });
        modelBuilder.Entity<Extract>(extract =>
        {
            extract.Property(entity => entity.Id).ValueGeneratedNever();
            extract.Property(entity => entity.Version).IsRecordVersion();
            extract.HasOne<Folder>().WithMany().HasForeignKey(entity => entity.FolderId);
        });
        modelBuilder.Entity<Shelf>().Property(entity => entity.Id).ValueGeneratedNever();
    }

    /// <summary>The root of a versioned record.</summary>
    internal sealed class Folder
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets the version.</summary>
        public long Version { get; private set; }

        /// <summary>Gets or sets the title.</summary>
        public string Title { get; set; } = "title";

        /// <summary>Gets or sets a value that is stored in the row of the folder.</summary>
        public Place Place { get; set; } = new("here");

        /// <summary>Gets the values that are stored as a list in the row of the folder.</summary>
        public List<Place> Visits { get; init; } = [];

        /// <summary>Gets or sets an owned entity that shares the table of the folder.</summary>
        public Cover Cover { get; set; } = new();

        /// <summary>Gets the owned entities with their own table.</summary>
        public List<Label> Labels { get; init; } = [];

        /// <summary>Gets the parts with a required foreign key.</summary>
        public List<Page> Pages { get; init; } = [];

        /// <summary>Gets the parts with an optional foreign key that the model declares as one.</summary>
        public List<Attachment> Attachments { get; init; } = [];

        /// <summary>Gets or sets the key of the shelf, which has no version.</summary>
        public Guid? ShelfId { get; set; }
    }

    /// <summary>A value of the folder.</summary>
    /// <param name="Name">The name.</param>
    internal sealed record Place(string Name);

    /// <summary>An owned entity in the table of the folder.</summary>
    internal sealed class Cover
    {
        /// <summary>Gets or sets the color.</summary>
        public string Color { get; set; } = "blue";
    }

    /// <summary>An owned entity with its own table.</summary>
    internal sealed class Label
    {
        /// <summary>Gets the name.</summary>
        public string Name { get; init; } = "label";

        /// <summary>Gets or sets the weight.</summary>
        public int Weight { get; set; }
    }

    /// <summary>A part of a folder.</summary>
    internal sealed class Page
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets or sets the folder.</summary>
        public Guid FolderId { get; set; }

        /// <summary>Gets or sets the text.</summary>
        public string Text { get; set; } = "text";

        /// <summary>Gets the notes.</summary>
        public List<Note> Notes { get; init; } = [];
    }

    /// <summary>A part of a page, and through it of a folder.</summary>
    internal sealed class Note
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets the page.</summary>
        public Guid PageId { get; init; }

        /// <summary>Gets or sets the text.</summary>
        public string Text { get; set; } = "text";
    }

    /// <summary>A part of a folder while it has one.</summary>
    internal sealed class Attachment
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets or sets the folder.</summary>
        public Guid? FolderId { get; set; }

        /// <summary>Gets or sets the name.</summary>
        public string Name { get; set; } = "name";
    }

    /// <summary>An entity that requires a folder and is not part of it.</summary>
    internal sealed class Bookmark
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets the folder.</summary>
        public Guid FolderId { get; init; }
    }

    /// <summary>An entity that a folder has at most one of and that is not part of it.</summary>
    internal sealed class Summary
    {
        /// <summary>Gets the key, which is the key of the folder.</summary>
        public Guid FolderId { get; init; }
    }

    /// <summary>An entity with an optional folder about which the model declares nothing.</summary>
    internal sealed class Remark
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets the folder.</summary>
        public Guid? FolderId { get; init; }
    }

    /// <summary>A versioned record that requires a folder.</summary>
    internal sealed class Extract
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();

        /// <summary>Gets the version.</summary>
        public long Version { get; private set; }

        /// <summary>Gets the folder.</summary>
        public Guid FolderId { get; init; }
    }

    /// <summary>An entity without a version that a folder can reference.</summary>
    internal sealed class Shelf
    {
        /// <summary>Gets the key.</summary>
        public Guid Id { get; init; } = Guid.CreateVersion7();
    }
}
