using Core;
using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

public sealed class EfBookStore(AppDbContext db) : IBookStore
{
    public IReadOnlyList<BookCopy> List() =>
        ReadCopies().OrderBy(row => row.Id).AsEnumerable().Select(ToDomain).ToList();

    public BookCopy? GetById(string id) =>
        ReadCopies().SingleOrDefault(row => row.Id == id) is { } row ? ToDomain(row) : null;

    public IReadOnlyList<BookCopy> Find(Func<BookCopy, bool> predicate) =>
        List().Where(predicate).ToList();

    public void Add(BookCopy item)
    {
        var copies = List();
        if (copies.Any(copy => copy.Id == item.Id))
            throw new DomainException($"Примірник {item.Id} уже існує.");
        ReplaceAll(copies.Append(item));
    }

    public void Update(BookCopy item)
    {
        var copies = List();
        if (copies.Any(copy => copy.Id == item.Id))
            ReplaceAll(copies.Select(copy => copy.Id == item.Id ? item : copy));
    }

    public bool Remove(string id)
    {
        var copies = List();
        if (!copies.Any(copy => copy.Id == id)) return false;
        ReplaceAll(copies.Where(copy => copy.Id != id));
        return true;
    }

    public void ReplaceAll(IEnumerable<BookCopy> items)
    {
        var desired = items.OrderBy(copy => copy.Id, StringComparer.Ordinal).ToList();
        var groups = desired.GroupBy(copy => copy.Isbn.ToUpperInvariant()).ToList();
        var desiredIsbns = groups.Select(group => group.Key).ToHashSet();
        var desiredIds = desired.Select(copy => copy.Id).ToHashSet(StringComparer.Ordinal);
        if (desiredIds.Count != desired.Count)
            throw new DomainException("Ідентифікатори примірників мають бути унікальними.");

        var books = db.Books.Include(row => row.Copies).ToList();
        var booksById = books.ToDictionary(row => row.Id, StringComparer.Ordinal);
        var booksByIsbn = books.ToDictionary(row => row.NormalizedIsbn);
        var copiesById = books.SelectMany(row => row.Copies).ToDictionary(row => row.Id, StringComparer.Ordinal);
        var retainedBooks = new HashSet<BookRow>();

        foreach (var group in groups)
        {
            var first = group.First();
            if (!booksByIsbn.TryGetValue(group.Key, out var book))
            {
                // Preserve the parent row on an ISBN change when the edition keeps its first copy.
                if (!booksById.TryGetValue(first.Id, out book) || desiredIsbns.Contains(book.NormalizedIsbn))
                {
                    string bookId = booksById.ContainsKey(first.Id) ? Guid.NewGuid().ToString("N") : first.Id;
                    book = new BookRow { Id = bookId };
                    db.Books.Add(book);
                }
            }

            retainedBooks.Add(book);
            book.Isbn = first.Isbn;
            book.NormalizedIsbn = group.Key;
            book.Title = first.Title;
            book.Author = first.Author;
            book.Year = first.Year;

            foreach (var item in group)
            {
                if (!copiesById.TryGetValue(item.Id, out var copy))
                {
                    copy = new CopyRow { Id = item.Id, Book = book, BookId = book.Id };
                    db.Copies.Add(copy);
                }
                copy.Book = book;
                copy.BookId = book.Id;
                copy.IsIssued = item.IsIssued;
            }
        }

        db.ChangeTracker.DetectChanges();
        db.Copies.RemoveRange(copiesById.Values.Where(row => !desiredIds.Contains(row.Id)));
        db.Books.RemoveRange(books.Where(row => !retainedBooks.Contains(row)));

        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            throw new DomainException("Видання з таким ISBN уже існує.", error);
        }
    }

    private IQueryable<CopyRow> ReadCopies() => db.Copies.AsNoTracking().Include(row => row.Book);

    private static BookCopy ToDomain(CopyRow row)
    {
        var book = BookCopy.Create(row.Id, row.Book.Isbn, row.Book.Title, row.Book.Author, row.Book.Year);
        if (row.IsIssued) book.Issue();
        return book;
    }
}
