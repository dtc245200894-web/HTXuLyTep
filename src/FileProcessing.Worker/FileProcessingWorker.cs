using FileProcessing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FileProcessing.Worker;

public sealed class FileProcessingWorker(
    ILogger<FileProcessingWorker> logger,
    IServiceScopeFactory scopeFactory,
    RabbitMqConnectionProvider rabbitMq) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<FileProcessingDbContext>();
            await database.Database.OpenConnectionAsync(stoppingToken);
            await database.Database.CloseConnectionAsync();
        }

        await using var connection = await rabbitMq.ConnectAsync(stoppingToken);
        if (!connection.IsOpen)
        {
            throw new InvalidOperationException("The Worker could not open a RabbitMQ connection.");
        }

        logger.LogInformation("Worker connected to SQLite and RabbitMQ. Message processing will be added later.");
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
