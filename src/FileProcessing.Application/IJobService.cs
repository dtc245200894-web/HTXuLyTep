using FileProcessing.Domain;

namespace FileProcessing.Application;

public interface IJobService
{
    Task<ProcessingJob?> CreateAsync(
        Guid fileId,
        string operation,
        string optionsJson,
        CancellationToken cancellationToken);
}
