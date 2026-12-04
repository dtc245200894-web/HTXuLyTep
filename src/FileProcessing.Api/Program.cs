using Microsoft.EntityFrameworkCore;
using FileProcessing.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddFileProcessingInfrastructure(
    builder.Configuration,
    builder.Environment.ContentRootPath);

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<FileProcessingDbContext>();
    await database.Database.MigrateAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapControllers();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi()
        .WithSummary("OpenAPI specification")
        .WithDescription("OpenAPI document for the file-processing API.");
}

app.Run();

/// <summary>Provides the application entry point for integration tests.</summary>
public partial class Program
{
}
