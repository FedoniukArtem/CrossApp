using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<BookRow> Books => Set<BookRow>();
    public DbSet<CopyRow> Copies => Set<CopyRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var book = modelBuilder.Entity<BookRow>();
        book.HasKey(row => row.Id);
        book.Property(row => row.Id).HasMaxLength(128);
        book.Property(row => row.Isbn).IsRequired().HasMaxLength(32);
        book.Property(row => row.NormalizedIsbn).IsRequired().HasMaxLength(32);
        book.Property(row => row.Title).IsRequired().HasMaxLength(200);
        book.Property(row => row.Author).HasMaxLength(120);
        book.Property(row => row.Year).IsRequired();
        book.HasIndex(row => row.NormalizedIsbn).IsUnique();

        var copy = modelBuilder.Entity<CopyRow>();
        copy.HasKey(row => row.Id);
        copy.Property(row => row.Id).HasMaxLength(128);
        copy.Property(row => row.BookId).IsRequired().HasMaxLength(128);
        copy.Property(row => row.IsIssued).IsRequired();
        book.HasMany(row => row.Copies).WithOne(row => row.Book)
            .HasForeignKey(row => row.BookId).OnDelete(DeleteBehavior.Cascade);
    }
}
