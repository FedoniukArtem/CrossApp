using Core.Dto;

namespace Api.Contracts;

public sealed record BookResponse(string Id, string Isbn, string Title, string? Author, int Year, int Copies)
{
    public static BookResponse From(CatalogBookDto book) =>
        new(book.Id, book.Isbn, book.Title, book.Author, book.Year, book.Copies);
}

public sealed record BookPage(IReadOnlyList<BookResponse> Items, int Total, int Page, int PageSize);
