using Web.Components;
using Web.Services;

var builder = WebApplication.CreateBuilder(args);

var apiBaseUrl = builder.Configuration["Api:BaseUrl"];
if (!Uri.TryCreate(apiBaseUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var apiAddress)
    || apiAddress.Scheme is not ("http" or "https"))
    throw new InvalidOperationException("Задайте HTTP(S) адресу в Api:BaseUrl.");

builder.Services.AddHttpClient<BooksApiClient>(client =>
{
    client.BaseAddress = apiAddress;
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
