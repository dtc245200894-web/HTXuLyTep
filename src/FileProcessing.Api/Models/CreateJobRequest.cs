using System.ComponentModel.DataAnnotations;

namespace FileProcessing.Api.Models;

/// <summary>Request to enqueue a file-processing job.</summary>
public sealed record CreateJobRequest
{
    /// <summary>Identifier of an uploaded file.</summary>
    [Required]
    public Guid FileId { get; init; }

    /// <summary>Processing operation to perform.</summary>
    [Required]
    public required string Operation { get; init; }

    /// <summary>Optional thumbnail dimensions.</summary>
    public ThumbnailOptionsRequest? Options { get; init; }
}

/// <summary>Output dimensions for a thumbnail job.</summary>
public sealed record ThumbnailOptionsRequest
{
    /// <summary>Thumbnail width in pixels.</summary>
    [Range(1, 4096)]
    public int Width { get; init; } = 320;

    /// <summary>Thumbnail height in pixels.</summary>
    [Range(1, 4096)]
    public int Height { get; init; } = 320;
}
