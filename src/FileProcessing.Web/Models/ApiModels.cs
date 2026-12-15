namespace FileProcessing.Web.Models;

public sealed record UploadedFileResponse(
    Guid Id,
    string OriginalName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset UploadedAt);

public sealed record CreateJobPayload(
    Guid FileId,
    string Operation,
    ThumbnailOptionsPayload? Options);

public sealed record ThumbnailOptionsPayload(int Width, int Height);

public sealed record CreatedJobResponse(
    Guid Id,
    Guid FileId,
    string Operation,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorMessage,
    string? ResultUrl);

public sealed record JobListPayload(
    IReadOnlyList<CreatedJobResponse> Items,
    int Limit,
    int Offset,
    int TotalCount);
