using FileProcessing.Worker;
using FileProcessing.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddFileProcessingInfrastructure(
    builder.Configuration,
    builder.Environment.ContentRootPath);
builder.Services.AddHostedService<FileProcessingWorker>();

var host = builder.Build();
host.Run();
