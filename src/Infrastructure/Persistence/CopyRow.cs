namespace Infrastructure.Persistence;

public sealed class CopyRow
{
    public string Id { get; set; } = string.Empty;
    public string BookId { get; set; } = string.Empty;
    public bool IsIssued { get; set; }
    public BookRow Book { get; set; } = null!;
}
