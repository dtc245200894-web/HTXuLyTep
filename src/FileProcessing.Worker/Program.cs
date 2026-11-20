using FileProcessing.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<FileProcessingWorker>();

var host = builder.Build();
host.Run();
