namespace FileProcessing.Domain;

public sealed class StoredFile
{
    private StoredFile()
    {
    }

    public StoredFile(
        Guid id,
        string originalName,
        string contentType,
        long sizeBytes,
        string storageFileName,
        DateTimeOffset uploadedAt)
    {
        Id = id;
        OriginalName = originalName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        StorageFileName = storageFileName;
        UploadedAt = uploadedAt;
    }

    public Guid Id { get; private set; }

    public string OriginalName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public string StorageFileName { get; private set; } = string.Empty;

    public DateTimeOffset UploadedAt { get; private set; }
}
