namespace Contracts;

public sealed record BookResponse(string Id, string Isbn, string Title, string? Author, int Year, int Copies);

public sealed record BookPage(IReadOnlyList<BookResponse> Items, int Total, int Page, int PageSize);
