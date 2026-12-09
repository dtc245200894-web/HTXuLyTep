using FileProcessing.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddHttpClient("FileProcessingApi", client =>
{
    var apiBaseUrl = builder.Configuration["ApiBaseUrl"];
    if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var address))
    {
        throw new InvalidOperationException("The FileProcessing API base URL is not configured.");
    }

    client.BaseAddress = address;
});
builder.Services.AddScoped(serviceProvider =>
    serviceProvider.GetRequiredService<IHttpClientFactory>()
        .CreateClient("FileProcessingApi"));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
