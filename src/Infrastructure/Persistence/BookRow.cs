namespace Infrastructure.Persistence;

public sealed class BookRow
{
    public string Id { get; set; } = string.Empty;
    public string Isbn { get; set; } = string.Empty;
    public string NormalizedIsbn { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Author { get; set; }
    public int Year { get; set; }
    public List<CopyRow> Copies { get; set; } = [];
}
