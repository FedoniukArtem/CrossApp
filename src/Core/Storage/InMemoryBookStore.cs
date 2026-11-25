using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

public sealed class InMemoryBookStore(IEnumerable<BookCopy>? seed = null) : IBookStore
{
    private readonly object _sync = new();
    private Dictionary<string, BookCopy> _items =
        (seed ?? []).ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<BookCopy> List()
    {
        lock (_sync) return _items.Values.ToList();
    }

    public BookCopy? GetById(string id)
    {
        lock (_sync) return _items.GetValueOrDefault(id);
    }

    public IReadOnlyList<BookCopy> Find(Func<BookCopy, bool> predicate) =>
        List().Where(predicate).ToList();

    public void Add(BookCopy item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_sync)
        {
            if (!_items.TryAdd(item.Id, item))
                throw new DomainException($"Запис з id={item.Id} вже існує.");
        }
    }

    public void Update(BookCopy item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_sync) _items[item.Id] = item;
    }

    public bool Remove(string id)
    {
        lock (_sync) return _items.Remove(id);
    }

    public void ReplaceAll(IEnumerable<BookCopy> items)
    {
        var next = new Dictionary<string, BookCopy>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (!next.TryAdd(item.Id, item))
                throw new DomainException($"Повторюваний ID примірника: {item.Id}");
        }
        lock (_sync) _items = next;
    }
}
