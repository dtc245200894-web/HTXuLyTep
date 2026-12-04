namespace FileProcessing.Api.Models;

/// <summary>Metadata for a file stored by the file-processing system.</summary>
public sealed record FileResponse(
    Guid Id,
    string OriginalName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);
