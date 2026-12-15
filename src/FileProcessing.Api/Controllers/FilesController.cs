using FileProcessing.Api.Models;
using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace FileProcessing.Api.Controllers;

/// <summary>Uploads files and retrieves their metadata.</summary>
[ApiController]
[Route("files")]
public sealed class FilesController(
    IFileService fileService,
    IJobService jobService) : ControllerBase
{
    /// <summary>Stores an uploaded file and returns its metadata.</summary>
    /// <param name="request">Multipart form containing the file.</param>
    /// <param name="cancellationToken">Token used to cancel the upload.</param>
    /// <returns>The created file metadata.</returns>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<FileResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [RequestSizeLimit(FileUploadConstraints.MaxFileSizeBytes + 1_048_576)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileUploadConstraints.MaxFileSizeBytes + 1_048_576)]
    public async Task<ActionResult<FileResponse>> Upload(
        [FromForm] UploadFileRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File.Length == 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The uploaded file is empty.");
        }

        if (request.File.Length > FileUploadConstraints.MaxFileSizeBytes)
        {
            return Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "The uploaded file is too large.",
                detail: $"Maximum file size is {FileUploadConstraints.MaxFileSizeBytes} bytes.");
        }

        await using var content = request.File.OpenReadStream();
        var storedFile = await fileService.UploadAsync(
            content,
            request.File.FileName,
            request.File.ContentType,
            request.File.Length,
            cancellationToken);

        var response = ToResponse(storedFile);
        return CreatedAtAction(nameof(GetById), new { id = storedFile.Id }, response);
    }

    /// <summary>Returns metadata for a previously uploaded file.</summary>
    /// <param name="id">The file identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the query.</param>
    /// <returns>The file metadata, or not found when the identifier is unknown.</returns>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<FileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FileResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var storedFile = await fileService.GetByIdAsync(id, cancellationToken);
        return storedFile is null ? NotFound() : Ok(ToResponse(storedFile));
    }

    /// <summary>Downloads the latest completed result for a file.</summary>
    /// <param name="id">The uploaded file identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the lookup.</param>
    [HttpGet("{id:guid}/result")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadResult(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await jobService.GetResultByFileIdAsync(id, cancellationToken);
        return result is null
            ? NotFound()
            : PhysicalFile(result.Path, result.ContentType, result.DownloadName);
    }

    private static FileResponse ToResponse(StoredFile file)
    {
        return new FileResponse(
            file.Id,
            file.OriginalName,
            file.ContentType,
            file.SizeBytes,
            file.UploadedAt);
    }
}
