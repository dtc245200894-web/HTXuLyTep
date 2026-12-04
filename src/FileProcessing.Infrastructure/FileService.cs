using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FileProcessing.Infrastructure;

public sealed class FileService(
    FileProcessingDbContext database,
    FileStoragePaths storagePaths,
    ILogger<FileService> logger) : IFileService
{
    public async Task<StoredFile> UploadAsync(
        Stream content,
        string originalName,
        string? contentType,
        long sizeBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (sizeBytes <= 0)
        {
            throw new ArgumentException("The uploaded file must not be empty.", nameof(sizeBytes));
        }

        if (sizeBytes > FileUploadConstraints.MaxFileSizeBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sizeBytes),
                $"The uploaded file cannot exceed {FileUploadConstraints.MaxFileSizeBytes} bytes.");
        }

        var safeOriginalName = Path.GetFileName((originalName ?? string.Empty).Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(safeOriginalName))
        {
            safeOriginalName = "file";
        }

        if (safeOriginalName.Length > 255)
        {
            safeOriginalName = safeOriginalName[^255..];
        }

        var safeContentType = string.IsNullOrWhiteSpace(contentType)
            ? "application/octet-stream"
            : contentType;
        if (safeContentType.Length > 255)
        {
            throw new ArgumentException("The content type is too long.", nameof(contentType));
        }

        var fileId = Guid.NewGuid();
        var storageFileName = $"{fileId:N}.bin";
        var filePath = Path.Combine(storagePaths.OriginalFilesDirectory, storageFileName);
        var storedFile = new StoredFile(
            fileId,
            safeOriginalName,
            safeContentType,
            sizeBytes,
            storageFileName,
            DateTimeOffset.UtcNow);

        try
        {
            await using (var output = new FileStream(
                filePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await content.CopyToAsync(output, cancellationToken);
                if (output.Length != sizeBytes)
                {
                    throw new InvalidDataException("The uploaded content length does not match its metadata.");
                }
            }

            database.Files.Add(storedFile);
            await database.SaveChangesAsync(cancellationToken);
            return storedFile;
        }
        catch
        {
            try
            {
                File.Delete(filePath);
            }
            catch (IOException cleanupException)
            {
                logger.LogError(
                    cleanupException,
                    "Could not remove incomplete upload {FilePath}.",
                    filePath);
            }

            throw;
        }
    }

    public Task<StoredFile?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return database.Files
            .AsNoTracking()
            .SingleOrDefaultAsync(file => file.Id == id, cancellationToken);
    }
}
