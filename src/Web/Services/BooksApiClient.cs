using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Contracts;
using Microsoft.AspNetCore.WebUtilities;

namespace Web.Services;

public sealed class BooksApiClient(HttpClient http)
{
    public Task<ApiResult<BookPage>> ListAsync(string author, string search, string sort, int page, CancellationToken ct)
    {
        var url = QueryHelpers.AddQueryString("api/books", new Dictionary<string, string?>
        {
            ["author"] = author,
            ["search"] = search,
            ["sort"] = sort,
            ["page"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["pageSize"] = "10"
        });
        return SendAsync<BookPage>(HttpMethod.Get, url, ct);
    }

    public Task<ApiResult<BookResponse>> FindAsync(string id, CancellationToken ct) =>
        SendAsync<BookResponse>(HttpMethod.Get, BookUrl(id), ct);

    public Task<ApiResult<BookResponse>> SaveAsync(string? id, SaveBookRequest book, CancellationToken ct) =>
        id is null
            ? SendAsync<BookResponse>(HttpMethod.Post, "api/books", ct, book)
            : SendAsync<BookResponse>(HttpMethod.Put, BookUrl(id), ct, book);

    public Task<ApiResult<BookResponse>> DeleteAsync(string id, CancellationToken ct) =>
        SendAsync<BookResponse>(HttpMethod.Delete, BookUrl(id), ct);

    private static string BookUrl(string id) => "api/books/" + Uri.EscapeDataString(id);

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, CancellationToken ct,
        SaveBookRequest? book = null) where T : class
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (book is not null) request.Content = JsonContent.Create(book);
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NoContent) return new(true);
            if (response.IsSuccessStatusCode)
            {
                var data = await response.Content.ReadFromJsonAsync<T>(ct);
                return data is null ? new(false, Message: "API повернув порожню відповідь.") : new(true, data);
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new(false, Message: "Видання не знайдено. Можливо, його вже видалили.");

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
            {
                var problem = await response.Content.ReadFromJsonAsync<ApiProblem>(ct);
                return new(false, Message: problem?.Detail ?? problem?.Title ?? "API відхилив запит.",
                    Errors: problem?.Errors);
            }

            return new(false, Message: $"API повернув помилку {(int)response.StatusCode}.");
        }
        catch (HttpRequestException)
        {
            return new(false, Message: "API недоступний. Перевірте, чи запущено src/Api.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, Message: "API не відповів вчасно. Спробуйте ще раз.");
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            return new(false, Message: "API повернув відповідь у неочікуваному форматі.");
        }
    }

    private sealed record ApiProblem(string? Title, string? Detail, Dictionary<string, string[]>? Errors);
}

public sealed record ApiResult<T>(bool Ok, T? Data = null, string? Message = null,
    Dictionary<string, string[]>? Errors = null) where T : class;
