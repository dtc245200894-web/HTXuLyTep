namespace FileProcessing.Api.Models;

/// <summary>Processing job details returned by the API.</summary>
public sealed record JobResponse(
    Guid Id,
    Guid FileId,
    string Operation,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorMessage,
    string? ResultUrl);

/// <summary>A page of processing jobs.</summary>
public sealed record JobListResponse(
    IReadOnlyList<JobResponse> Items,
    int Limit,
    int Offset,
    int TotalCount);
