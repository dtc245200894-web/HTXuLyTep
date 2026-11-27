using FileProcessing.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddFileProcessingInfrastructure(
    builder.Configuration,
    builder.Environment.ContentRootPath);

var app = builder.Build();

app.MapControllers();

app.Run();

public partial class Program
{
}
