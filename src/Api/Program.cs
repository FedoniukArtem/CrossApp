using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Contracts;
using Core.Abstractions;
using Core.Services;
using FluentValidation;
using Infrastructure;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables("CROSSAPP_").AddCommandLine(args);
var webOrigin = builder.Configuration["Cors:WebOrigin"]
    ?? throw new InvalidOperationException("Не задано Cors:WebOrigin.");
builder.Services.AddCors(options => options.AddPolicy("Web", policy =>
    policy.WithOrigins(webOrigin).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict);
builder.Services.AddSingleton<IValidator<SaveBookRequest>, SaveBookValidator>();
builder.Services.AddDbContext<AppDbContext>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var environment = services.GetRequiredService<IWebHostEnvironment>();
    var connection = new SqliteConnectionStringBuilder(configuration.GetConnectionString("AppDb")
        ?? "Data Source=data/app.db");
    connection.DataSource = Path.GetFullPath(connection.DataSource, environment.ContentRootPath);
    Directory.CreateDirectory(Path.GetDirectoryName(connection.DataSource)!);
    connection.ForeignKeys = true;
    options.UseSqlite(connection.ConnectionString);
});
builder.Services.AddSingleton(_ => new SemaphoreSlim(1, 1));
builder.Services.AddScoped<IBookStore, EfBookStore>();
builder.Services.AddScoped(provider =>
{
    var catalog = new BookCatalogService(provider.GetRequiredService<IBookStore>(),
        provider.GetRequiredService<SemaphoreSlim>());
    var logger = provider.GetRequiredService<ILogger<BookCatalogService>>();
    catalog.Changed += (_, change) => logger.LogInformation(
        "{Kind}: {Id} {Title}", change.Kind, change.CopyId, change.Title);
    return catalog;
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors("Web");
if (app.Environment.IsDevelopment())
{
    using (var scope = app.Services.CreateScope())
    {
        if (scope.ServiceProvider.GetRequiredService<IBookStore>() is EfBookStore)
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.WithTitle("CrossApp Library API"));
}
app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));
app.MapBooks();
app.Run();

public partial class Program;
