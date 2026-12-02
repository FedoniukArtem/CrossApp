using Api.Validation;
using Contracts;
using Core.Dto;
using Core.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

public static class BookEndpoints
{
    public static void MapBooks(this WebApplication app)
    {
        var group = app.MapGroup("/api/books").WithTags("Books");
        group.MapGet("", List).WithName("ListBooks")
            .WithSummary("Список книг із пошуком, фільтром автора та пагінацією");
        group.MapGet("/{id}", Get).WithName("GetBook").WithSummary("Отримати видання за ID");
        group.MapPost("", Create).WithName("CreateBook").WithSummary("Створити видання")
            .AddEndpointFilter<BookValidationFilter>().ProducesValidationProblem().ProducesProblem(409);
        group.MapPut("/{id}", Update).WithName("UpdateBook").WithSummary("Замінити дані видання")
            .AddEndpointFilter<BookValidationFilter>().ProducesValidationProblem().ProducesProblem(409);
        group.MapDelete("/{id}", Delete).WithName("DeleteBook").WithSummary("Видалити видання")
            .ProducesProblem(409);
    }

    private static async Task<Results<Ok<BookPage>, ValidationProblem>> List(
        BookCatalogService service, CancellationToken ct,
        string? author = null, string? search = null, int page = 1, int pageSize = 20, string? sort = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1) errors["page"] = ["Номер сторінки має бути більшим за нуль."];
        if (pageSize is < 1 or > 100) errors["pageSize"] = ["Розмір сторінки має бути від 1 до 100."];
        if (sort is not (null or "title" or "title-desc" or "year-desc" or "copies-desc"))
            errors["sort"] = ["Невідомий порядок сортування."];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var books = await service.ListAsync(ct);
        var query = books.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(author))
            query = query.Where(book => book.Author?.Contains(author.Trim(), StringComparison.OrdinalIgnoreCase) == true);
        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();
            query = query.Where(book => book.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                book.Isbn.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                book.Author?.Contains(term, StringComparison.OrdinalIgnoreCase) == true);
        }
        var ordered = sort switch
        {
            "title-desc" => query.OrderByDescending(book => book.Title, StringComparer.Ordinal),
            "year-desc" => query.OrderByDescending(book => book.Year),
            "copies-desc" => query.OrderByDescending(book => book.Copies),
            _ => query.OrderBy(book => book.Title, StringComparer.Ordinal)
        };
        var filtered = ordered.ThenBy(book => book.Id, StringComparer.Ordinal).ToList();
        long skip = (long)(page - 1) * pageSize;
        var items = skip >= filtered.Count ? [] : filtered.Skip((int)skip).Take(pageSize).Select(ToResponse).ToList();
        return TypedResults.Ok(new BookPage(items, filtered.Count, page, pageSize));
    }

    private static async Task<Results<Ok<BookResponse>, NotFound>> Get(
        string id, BookCatalogService service, CancellationToken ct) =>
        await service.FindAsync(id, ct) is { } book
            ? TypedResults.Ok(ToResponse(book)) : TypedResults.NotFound();

    private static async Task<Created<BookResponse>> Create(
        SaveBookRequest request, BookCatalogService service, CancellationToken ct)
    {
        var book = await service.AddAsync(request.Isbn, request.Title, request.Author, request.Year, request.Copies, ct);
        return TypedResults.Created($"/api/books/{book.Id}", ToResponse(book));
    }

    private static async Task<Results<Ok<BookResponse>, NotFound>> Update(
        string id, SaveBookRequest request, BookCatalogService service, CancellationToken ct) =>
        await service.UpdateAsync(id, request.Isbn, request.Title, request.Author, request.Year, request.Copies, ct) is { } book
            ? TypedResults.Ok(ToResponse(book)) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> Delete(
        string id, BookCatalogService service, CancellationToken ct) =>
        await service.RemoveAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static BookResponse ToResponse(CatalogBookDto book) =>
        new(book.Id, book.Isbn, book.Title, book.Author, book.Year, book.Copies);
}
