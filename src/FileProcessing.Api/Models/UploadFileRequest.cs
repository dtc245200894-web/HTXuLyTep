using System.ComponentModel.DataAnnotations;

namespace FileProcessing.Api.Models;

/// <summary>Multipart form data for uploading a file.</summary>
public sealed record UploadFileRequest
{
    /// <summary>The file content to store for later processing.</summary>
    [Required]
    public required IFormFile File { get; init; }
}
