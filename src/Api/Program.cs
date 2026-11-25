using Api.Contracts;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core;
using Core.Abstractions;
using Core.Configuration;
using Core.Services;
using Core.Storage;
using FluentValidation;
using Microsoft.AspNetCore.Routing;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables("CROSSAPP_").AddCommandLine(args);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict);
builder.Services.AddSingleton<IValidator<SaveBookRequest>, SaveBookValidator>();
builder.Services.AddSingleton<IBookStore>(_ =>
{
    if (!builder.Configuration.GetValue<bool>("Storage:UseFile"))
        return new InMemoryBookStore(SampleData.Books());
    var storage = builder.Configuration.GetSection("Storage").Get<StorageOptions>() ?? new StorageOptions();
    storage.DataPath = Environment.GetEnvironmentVariable("CROSSAPP_DATA_PATH") ?? storage.DataPath;
    return new FileBookStore(storage.ResolveFullPath(AppContext.BaseDirectory));
});
builder.Services.AddSingleton(provider =>
{
    var catalog = new BookCatalogService(provider.GetRequiredService<IBookStore>());
    var logger = provider.GetRequiredService<ILogger<BookCatalogService>>();
    catalog.Changed += (_, change) => logger.LogInformation(
        "{Kind}: {Id} {Title}", change.Kind, change.CopyId, change.Title);
    return catalog;
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.WithTitle("CrossApp Library API"));
}
app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));
app.MapBooks();
app.Run();

public partial class Program;
