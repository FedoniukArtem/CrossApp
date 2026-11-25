namespace Core.Dto;

public sealed record CatalogBookDto(
    string Id, string Isbn, string Title, string? Author, int Year, int Copies);
