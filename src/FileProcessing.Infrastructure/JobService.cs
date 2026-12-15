using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FileProcessing.Infrastructure;

public sealed class JobService(
    FileProcessingDbContext database,
    IJobMessagePublisher messagePublisher,
    FileStoragePaths storagePaths,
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

    public Task<ProcessingJob?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        return database.Jobs
            .AsNoTracking()
            .SingleOrDefaultAsync(job => job.Id == id, cancellationToken);
    }

    public async Task<JobPage> GetPageAsync(
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        var jobs = database.Jobs.AsNoTracking();
        var totalCount = await jobs.CountAsync(cancellationToken);
        var items = await database.Jobs
            .FromSql(
                $"SELECT * FROM Jobs ORDER BY CreatedAt DESC, Id LIMIT {limit} OFFSET {offset}")
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return new JobPage(items, limit, offset, totalCount);
    }

    public async Task<FileResultDownload?> GetResultByFileIdAsync(
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var jobs = await database.Jobs
            .AsNoTracking()
            .Where(candidate =>
                candidate.FileId == fileId &&
                candidate.Status == JobStatus.Completed &&
                candidate.ResultFileName != null)
            .ToListAsync(cancellationToken);
        var job = jobs
            .OrderByDescending(candidate => candidate.CompletedAt)
            .FirstOrDefault();

        return CreateDownload(job);
    }

    public async Task<FileResultDownload?> GetResultByJobIdAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await database.Jobs
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == jobId &&
                             candidate.Status == JobStatus.Completed &&
                             candidate.ResultFileName != null,
                cancellationToken);

        return CreateDownload(job);
    }

    private FileResultDownload? CreateDownload(ProcessingJob? job)
    {
        if (job?.ResultFileName is null)
        {
            return null;
        }

        var resultPath = Path.GetFullPath(
            Path.Combine(storagePaths.ResultsDirectory, job.ResultFileName));
        if (!File.Exists(resultPath))
        {
            return null;
        }

        var extension = Path.GetExtension(job.ResultFileName);
        var contentType = extension.ToLowerInvariant() switch
        {
            ".jpg" => "image/jpeg",
            ".pdf" => "application/pdf",
            ".gz" => "application/gzip",
            _ => "application/octet-stream"
        };

        return new FileResultDownload(resultPath, job.ResultFileName, contentType);
    }
}
