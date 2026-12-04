namespace FileProcessing.Api.Models;

/// <summary>Processing job details returned by the API.</summary>
public sealed record JobResponse(
    Guid Id,
    Guid FileId,
    string Operation,
    string Status,
    DateTimeOffset CreatedAt);
