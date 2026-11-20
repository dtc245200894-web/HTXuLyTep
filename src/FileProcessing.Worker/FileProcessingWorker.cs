namespace FileProcessing.Worker;

public sealed class FileProcessingWorker(ILogger<FileProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("File processing worker started.");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
