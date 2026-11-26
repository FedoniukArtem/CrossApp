using Core.Abstractions;
using Core.Domain;
using Core.Dto;
using Core.Events;

namespace Core.Services;

public sealed class BookCatalogService(IBookStore store, SemaphoreSlim? sharedGate = null) : IDisposable
{
    private readonly SemaphoreSlim _gate = sharedGate ?? new(1, 1);
    public event EventHandler<CatalogChangedEventArgs>? Changed;

    public Task<IReadOnlyList<CatalogBookDto>> ListAsync(CancellationToken ct = default) =>
        ExecuteAsync<IReadOnlyList<CatalogBookDto>>(() => Editions(store.List()), ct);

    public Task<CatalogBookDto?> FindAsync(string id, CancellationToken ct = default) =>
        ExecuteAsync(() => Editions(store.List()).FirstOrDefault(book => book.Id == id), ct);

    public Task<CatalogBookDto> AddAsync(
        string isbn, string title, string author, int year, int copies, CancellationToken ct = default) =>
        ExecuteAsync(() =>
        {
            var all = store.List().ToList();
            CheckIsbn(all, isbn);
            var created = MakeCopies(Guid.NewGuid().ToString("N"), isbn, title, author, year, copies, []);
            ct.ThrowIfCancellationRequested();
            store.ReplaceAll(all.Concat(created));
            Notify(CatalogChangeKind.BookAdded, created[0]);
            return Editions(created)[0];
        }, ct);

    public Task<CatalogBookDto?> UpdateAsync(
        string id, string isbn, string title, string author, int year, int copies, CancellationToken ct = default) =>
        ExecuteAsync<CatalogBookDto?>(() =>
        {
            var all = store.List();
            var edition = Editions(all).FirstOrDefault(book => book.Id == id);
            if (edition is null) return null;
            var current = all.Where(book => book.Isbn.Equals(edition.Isbn, StringComparison.OrdinalIgnoreCase))
                .OrderBy(book => book.Id, StringComparer.Ordinal).ToList();
            var rest = all.Except(current).ToList();
            CheckIsbn(rest, isbn);
            var replacement = MakeCopies(id, isbn, title, author, year, copies, current);
            ct.ThrowIfCancellationRequested();
            store.ReplaceAll(rest.Concat(replacement));
            Notify(CatalogChangeKind.BookUpdated, replacement[0]);
            return Editions(replacement)[0];
        }, ct);

    public Task<bool> RemoveAsync(string id, CancellationToken ct = default) =>
        ExecuteAsync(() =>
        {
            var all = store.List();
            var edition = Editions(all).FirstOrDefault(book => book.Id == id);
            if (edition is null) return false;
            var current = all.Where(book => book.Isbn.Equals(edition.Isbn, StringComparison.OrdinalIgnoreCase)).ToList();
            if (current.Any(book => book.IsIssued))
                throw new DomainException("Спочатку поверніть усі видані примірники.");
            ct.ThrowIfCancellationRequested();
            store.ReplaceAll(all.Except(current));
            Notify(CatalogChangeKind.BookRemoved, current[0]);
            return true;
        }, ct);

    private async Task<T> ExecuteAsync<T>(Func<T> operation, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            return operation();
        }
        finally { _gate.Release(); }
    }

    private static List<CatalogBookDto> Editions(IEnumerable<BookCopy> source) =>
        source.GroupBy(book => book.Isbn, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var first = group.OrderBy(book => book.Id, StringComparer.Ordinal).First();
                return new CatalogBookDto(first.Id, first.Isbn, first.Title, first.Author, first.Year, group.Count());
            })
            .OrderBy(book => book.Id, StringComparer.Ordinal).ToList();

    private static void CheckIsbn(IEnumerable<BookCopy> books, string isbn)
    {
        if (books.Any(book => book.Isbn.Equals(isbn.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new DomainException("Видання з таким ISBN уже існує.");
    }

    private static List<BookCopy> MakeCopies(
        string id, string isbn, string title, string author, int year, int count, IReadOnlyList<BookCopy> previous)
    {
        if (count is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(count));
        var required = previous.Where(book => book.Id == id || book.IsIssued).ToList();
        if (required.Count > count)
            throw new DomainException("Кількість примірників замала для збереження відкритих видач.");
        var retained = required.Concat(previous.Except(required)).Take(count).ToList();
        var result = new List<BookCopy>(count);
        for (int i = 0; i < count; i++)
        {
            string copyId = i < retained.Count ? retained[i].Id : i == 0 ? id : id + "-" + Guid.NewGuid().ToString("N");
            var copy = BookCopy.Create(copyId, isbn, title, author, year);
            if (i < retained.Count && retained[i].IsIssued) copy.Issue();
            result.Add(copy);
        }
        return result;
    }

    private void Notify(CatalogChangeKind kind, BookCopy book) =>
        Changed?.Invoke(this, new CatalogChangedEventArgs(kind, book.Id, title: book.Title));

    public void Dispose()
    {
        if (sharedGate is null) _gate.Dispose();
    }
}
