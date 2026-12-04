using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FileProcessing.Infrastructure;

public sealed class JobService(
    FileProcessingDbContext database,
    IJobMessagePublisher messagePublisher,
    ILogger<JobService> logger) : IJobService
{
    public async Task<ProcessingJob?> CreateAsync(
        Guid fileId,
        string operation,
        string optionsJson,
        CancellationToken cancellationToken)
    {
        var fileExists = await database.Files
            .AnyAsync(file => file.Id == fileId, cancellationToken);
        if (!fileExists)
        {
            return null;
        }

        var job = new ProcessingJob(
            Guid.NewGuid(),
            fileId,
            operation,
            optionsJson,
            DateTimeOffset.UtcNow);

        database.Jobs.Add(job);
        await database.SaveChangesAsync(cancellationToken);

        try
        {
            await messagePublisher.PublishAsync(
                new ProcessJobMessage(job.Id),
                cancellationToken);
        }
        catch (JobQueueUnavailableException exception)
        {
            job.MarkAsFailed(
                "The job could not be published to the message queue.",
                DateTimeOffset.UtcNow);
            await database.SaveChangesAsync(CancellationToken.None);

            logger.LogError(exception, "Could not enqueue job {JobId}.", job.Id);
            throw new JobDispatchException(job.Id, exception);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            job.MarkAsFailed("The job enqueue request was cancelled.", DateTimeOffset.UtcNow);
            await database.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        return job;
    }
}
