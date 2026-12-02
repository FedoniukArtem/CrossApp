using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Contracts;
using Core.Abstractions;
using Core.Domain;
using Core.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Api.Tests;

public sealed class BookApiTests
{
    private static SaveBookRequest Book(string isbn = "ISBN-TEST", string title = "Кобзар", string author = "Тарас Шевченко") =>
        new(isbn, title, author, 2020, 3);

    [Fact]
    public async Task CreateReadUpdateDelete_UsesLocationAndCorrectStatusCodes()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var created = await client.PostAsJsonAsync("/api/books", Book());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);
        var book = await created.Content.ReadFromJsonAsync<BookResponse>();
        Assert.NotNull(book);
        Assert.Equal(3, book.Copies);
        var read = await client.GetAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(book, await read.Content.ReadFromJsonAsync<BookResponse>());

        var replacement = Book() with { Title = "Кобзар — нове видання", Copies = 2 };
        var updated = await client.PutAsJsonAsync(created.Headers.Location, replacement);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedBook = await updated.Content.ReadFromJsonAsync<BookResponse>();
        Assert.Equal(book.Id, updatedBook!.Id);
        Assert.Equal(2, updatedBook.Copies);
        Assert.Equal(replacement.Title, updatedBook.Title);
        var invalid = await client.PutAsJsonAsync(created.Headers.Location, replacement with { Title = "" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(created.Headers.Location)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(created.Headers.Location)).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"isbn\":\"A\",\"title\":\"X\",\"author\":\"Y\",\"year\":\"abc\",\"copies\":1}")]
    [InlineData("{\"isbn\":\"\",\"title\":\" \",\"author\":null,\"year\":-1,\"copies\":0}")]
    public async Task InvalidBody_ReturnsValidationProblem(string json)
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var response = await client.PostAsync("/api/books", new StringContent(json, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(400, problem.RootElement.GetProperty("status").GetInt32());
        Assert.True(problem.RootElement.GetProperty("errors").EnumerateObject().Any());
    }

    [Fact]
    public async Task Validation_ReportsAllInvalidFieldsAndLengthLimits()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var request = new SaveBookRequest(new string('x', 33), new string('x', 201), new string('x', 121), 0, 1001);
        var response = await client.PostAsJsonAsync("/api/books", request);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = json.RootElement.GetProperty("errors");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(new[] { "author", "copies", "isbn", "title", "year" },
            errors.EnumerateObject().Select(property => property.Name).OrderBy(name => name));
    }

    [Fact]
    public async Task DuplicateIsbn_ReturnsConflictAndKeepsOneBook()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/books", Book())).StatusCode);
        var duplicate = await client.PostAsJsonAsync("/api/books", Book(" isbn-test "));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var page = await client.GetFromJsonAsync<BookPage>("/api/books");
        Assert.Equal(1, page!.Total);
    }

    [Fact]
    public async Task List_FiltersAuthorAndSearchAndPaginates()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/books", Book("ISBN-1", "Книга А", "Автор"));
        await client.PostAsJsonAsync("/api/books", Book("ISBN-2", "Книга Б", "Автор"));
        await client.PostAsJsonAsync("/api/books", Book("ISBN-3", "Інша книга", "Інший"));
        var first = await client.GetFromJsonAsync<BookPage>("/api/books?author=" + Uri.EscapeDataString("АВТОР") +
            "&search=" + Uri.EscapeDataString("книга") + "&page=1&pageSize=1");
        var second = await client.GetFromJsonAsync<BookPage>("/api/books?author=" + Uri.EscapeDataString("автор") +
            "&page=2&pageSize=1");
        Assert.Equal(2, first!.Total);
        var descending = await client.GetFromJsonAsync<BookPage>("/api/books?sort=title-desc&pageSize=1");
        Assert.Equal("Книга Б", Assert.Single(descending!.Items).Title);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/books?sort=unknown")).StatusCode);
        Assert.Single(first.Items);
        Assert.NotEqual(first.Items[0].Id, Assert.Single(second!.Items).Id);
        Assert.Empty((await client.GetFromJsonAsync<BookPage>("/api/books?page=2147483647&pageSize=100"))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/books?page=0&pageSize=101")).StatusCode);
    }

    [Fact]
    public async Task CorsPreflight_AllowsOnlyConfiguredWebOrigin()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        using var accepted = await PreflightAsync("http://localhost:5090");
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Equal("http://localhost:5090", Assert.Single(accepted.Headers.GetValues("Access-Control-Allow-Origin")));

        using var other = await PreflightAsync("http://localhost:5091");
        Assert.False(other.Headers.Contains("Access-Control-Allow-Origin"));

        async Task<HttpResponseMessage> PreflightAsync(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/books/any-id");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "PUT");
            request.Headers.Add("Access-Control-Request-Headers", "content-type");
            return await client.SendAsync(request);
        }
    }

    [Fact]
    public async Task MissingBook_Returns404ForReadUpdateDelete()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/books/missing")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/books/missing", Book())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/books/missing")).StatusCode);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApiAndScalar_AreAvailableOnlyInDevelopment(string environment, HttpStatusCode expected)
    {
        await using var factory = new ApiFactory(environment: environment);
        using var client = factory.CreateClient();
        var document = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(expected, document.StatusCode);
        var scalar = await client.GetAsync("/scalar/v1");
        Assert.Equal(expected, scalar.StatusCode);
        if (environment == "Development")
        {
            using var json = JsonDocument.Parse(await document.Content.ReadAsStringAsync());
            var paths = json.RootElement.GetProperty("paths");
            Assert.True(paths.GetProperty("/api/books").TryGetProperty("post", out _));
            Assert.True(paths.GetProperty("/api/books/{id}").TryGetProperty("put", out _));
            Assert.Contains("scalar", await scalar.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ParallelRequests_KeepAllBooksAndRejectDuplicateIsbn()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var responses = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(i => client.PostAsJsonAsync("/api/books", Book($"ISBN-{i}"))));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var duplicate = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => client.PostAsJsonAsync("/api/books", Book("ONE-ISBN"))));
        Assert.Single(duplicate, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, duplicate.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(21, (await client.GetFromJsonAsync<BookPage>("/api/books"))!.Total);
    }

    [Fact]
    public async Task IssuedCopies_CannotBeRemovedByUpdateOrDelete()
    {
        var first = BookCopy.Create("COPY-1", "ISBN-1", "Кобзар", "Автор", 2020);
        var second = BookCopy.Create("COPY-2", "ISBN-1", "Кобзар", "Автор", 2020);
        first.Issue();
        second.Issue();
        await using var factory = new ApiFactory(new InMemoryBookStore([first, second]));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/books/COPY-1",
            Book("ISBN-1") with { Copies = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync("/api/books/COPY-1")).StatusCode);
        Assert.Equal(2, (await client.GetFromJsonAsync<BookResponse>("/api/books/COPY-1"))!.Copies);
    }

    [Fact]
    public async Task UnexpectedFailure_ReturnsGenericProblemWithoutInternalDetails()
    {
        await using var factory = new ApiFactory(new BrokenStore());
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/books");
        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("PRIVATE-DISK-PATH", body);
        Assert.DoesNotContain("Exception", body);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task FileStore_PreservesBookBetweenHostInstances()
    {
        string directory = Path.Combine(Path.GetTempPath(), "crossapp-api-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "library.json");
        try
        {
            Uri location;
            await using (var factory = new ApiFactory(new FileBookStore(path)))
            {
                using var client = factory.CreateClient();
                var created = await client.PostAsJsonAsync("/api/books", Book());
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
                location = created.Headers.Location!;
            }
            await using var second = new ApiFactory(new FileBookStore(path));
            using var secondClient = second.CreateClient();
            Assert.Equal(3, (await secondClient.GetFromJsonAsync<BookResponse>(location))!.Copies);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class ApiFactory(IBookStore? store = null, string environment = "Development") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IBookStore>();
                services.AddSingleton<IBookStore>(store ?? new InMemoryBookStore());
            });
        }
    }

    [Fact]
    public async Task Sqlite_PreservesBookAndCopiesAfterRestartAndDeletesCopiesWithBook()
    {
        string path = Path.Combine(Path.GetTempPath(), "crossapp-" + Guid.NewGuid().ToString("N") + ".db");
        string connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();

        using var template = new WebApplicationFactory<Program>();
        WebApplicationFactory<Program> NewHost() => template.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:AppDb"] = connectionString }));
        });

        try
        {
            Uri location;
            await using (var first = NewHost())
            {
                using var client = first.CreateClient();
                var created = await client.PostAsJsonAsync("/api/books", Book());
                Assert.Equal(HttpStatusCode.Created, created.StatusCode);
                location = created.Headers.Location!;
                var duplicate = await client.PostAsJsonAsync("/api/books", Book("isbn-test"));
                Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
                var update = await client.PutAsJsonAsync(location, Book("ISBN-UPDATED") with { Copies = 2 });
                Assert.Equal(HttpStatusCode.OK, update.StatusCode);
            }

            await using var second = NewHost();
            using var secondClient = second.CreateClient();
            var saved = await secondClient.GetFromJsonAsync<BookResponse>(location);
            Assert.Equal("ISBN-UPDATED", saved!.Isbn);
            Assert.Equal(2, saved.Copies);
            Assert.Equal(HttpStatusCode.NoContent, (await secondClient.DeleteAsync(location)).StatusCode);

            using var db = new SqliteConnection(connectionString);
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM Copies";
            Assert.Equal(0L, command.ExecuteScalar());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class BrokenStore : IBookStore
    {
        public IReadOnlyList<BookCopy> List() => throw new IOException("PRIVATE-DISK-PATH");
        public BookCopy? GetById(string id) => throw new NotSupportedException();
        public IReadOnlyList<BookCopy> Find(Func<BookCopy, bool> predicate) => throw new NotSupportedException();
        public void Add(BookCopy item) => throw new NotSupportedException();
        public void Update(BookCopy item) => throw new NotSupportedException();
        public bool Remove(string id) => throw new NotSupportedException();
        public void ReplaceAll(IEnumerable<BookCopy> items) => throw new NotSupportedException();
    }
}
