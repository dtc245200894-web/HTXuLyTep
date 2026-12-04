using FileProcessing.Domain;

namespace FileProcessing.Application;

public interface IFileService
{
    Task<StoredFile> UploadAsync(
        Stream content,
        string originalName,
        string? contentType,
        long sizeBytes,
        CancellationToken cancellationToken);

    Task<StoredFile?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
}
