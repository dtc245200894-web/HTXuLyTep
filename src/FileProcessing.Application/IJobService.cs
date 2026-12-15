using FileProcessing.Domain;

namespace FileProcessing.Application;

public interface IJobService
{
    Task<ProcessingJob?> CreateAsync(
        Guid fileId,
        string operation,
        string optionsJson,
        CancellationToken cancellationToken);

    Task<ProcessingJob?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<JobPage> GetPageAsync(int limit, int offset, CancellationToken cancellationToken);

    Task<FileResultDownload?> GetResultByFileIdAsync(
        Guid fileId,
        CancellationToken cancellationToken);

    Task<FileResultDownload?> GetResultByJobIdAsync(
        Guid jobId,
        CancellationToken cancellationToken);
}

public sealed record JobPage(
    IReadOnlyList<ProcessingJob> Items,
    int Limit,
    int Offset,
    int TotalCount);

public sealed record FileResultDownload(
    string Path,
    string DownloadName,
    string ContentType);
