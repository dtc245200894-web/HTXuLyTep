using System.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client.Exceptions;

namespace FileProcessing.Infrastructure;

public sealed class FileProcessingDependencyCheck(
    FileProcessingDbContext database,
    FileStoragePaths storagePaths,
    RabbitMqConnectionProvider rabbitMq,
    ILogger<FileProcessingDependencyCheck> logger)
{
    public async Task<FileProcessingDependencyStatus> CheckAsync(
        CancellationToken cancellationToken = default)
    {
        var databaseAvailable = false;
        try
        {
            await database.Database.OpenConnectionAsync(cancellationToken);
            databaseAvailable =
                database.Database.GetDbConnection().State == ConnectionState.Open;
        }
        catch (SqliteException exception)
        {
            logger.LogWarning(exception, "SQLite database is unavailable.");
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }

        var fileStorageAvailable =
            Directory.Exists(storagePaths.OriginalFilesDirectory) &&
            Directory.Exists(storagePaths.ResultsDirectory);

        var rabbitMqAvailable = false;
        try
        {
            await using var connection = await rabbitMq.ConnectAsync(cancellationToken);
            rabbitMqAvailable = connection.IsOpen;
        }
        catch (BrokerUnreachableException exception)
        {
            logger.LogWarning(exception, "RabbitMQ is unavailable.");
        }

        return new FileProcessingDependencyStatus(
            databaseAvailable && fileStorageAvailable && rabbitMqAvailable,
            databaseAvailable,
            fileStorageAvailable,
            rabbitMqAvailable);
    }
}
