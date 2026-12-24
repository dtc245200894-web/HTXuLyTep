using System.Text.Json;
using FileProcessing.Api.Models;
using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace FileProcessing.Api.Controllers;

/// <summary>Creates and queries asynchronous file-processing jobs.</summary>
[ApiController]
[Route("jobs")]
public sealed class JobsController(IJobService jobService, IFileService fileService) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int DefaultPageSize = 25;
    private const int MaximumPageSize = 100;

    /// <summary>Returns a page of processing jobs, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<JobListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<JobListResponse>> GetPage(
        [FromQuery] int limit = DefaultPageSize,
        [FromQuery] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > MaximumPageSize || offset < 0)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid pagination values.",
                detail: $"Limit must be between 1 and {MaximumPageSize}; offset cannot be negative.");
        }

        var page = await jobService.GetPageAsync(limit, offset, cancellationToken);
        return Ok(new JobListResponse(
            page.Items.Select(ToResponse).ToArray(),
            page.Limit,
            page.Offset,
            page.TotalCount));
    }

    /// <summary>Returns details and the current status of a processing job.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<JobResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<JobResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var job = await jobService.GetByIdAsync(id, cancellationToken);
        return job is null ? NotFound() : Ok(ToResponse(job));
    }

    /// <summary>Downloads the completed result for a specific processing job.</summary>
    [HttpGet("{id:guid}/result")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadResult(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await jobService.GetResultByJobIdAsync(id, cancellationToken);
        return result is null
            ? NotFound()
            : PhysicalFile(result.Path, result.ContentType, result.DownloadName);
    }

    /// <summary>Persists a processing job and enqueues it for a worker.</summary>
    /// <param name="request">The file and operation to process.</param>
    /// <param name="cancellationToken">Token used to cancel the request.</param>
    /// <returns>The accepted job.</returns>
    [HttpPost]
    [ProducesResponseType<JobResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<JobResponse>> Create(
        [FromBody] CreateJobRequest request,
        CancellationToken cancellationToken)
    {
        if (request.FileId == Guid.Empty)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "A valid fileId is required.");
        }

        var operation = request.Operation.Trim().ToLowerInvariant();
        if (operation is not ("thumbnail" or "docx-to-pdf" or "compress-docx"))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The requested operation is not supported.",
                detail: "Supported operations are 'thumbnail', 'docx-to-pdf', and 'compress-docx'.");
        }

        var storedFile = await fileService.GetByIdAsync(request.FileId, cancellationToken);
        if (storedFile is null)
        {
            return NotFound();
        }

        var extension = Path.GetExtension(storedFile.OriginalName);
        var allowed = operation switch
        {
            "thumbnail" => extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".webp", StringComparison.OrdinalIgnoreCase),
            "docx-to-pdf" or "compress-docx" =>
                extension.Equals(".docx", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (!allowed)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "This operation does not support the uploaded file type.");
        }

        if (operation == "thumbnail" &&
            (request.Options?.Width is < 1 or > 4096 ||
             request.Options?.Height is < 1 or > 4096))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Thumbnail dimensions must be between 1 and 4096 pixels.");
        }

        var optionsJson = operation == "thumbnail"
            ? JsonSerializer.Serialize(request.Options ?? new ThumbnailOptionsRequest(), JsonOptions)
            : "{}";

        try
        {
            var job = await jobService.CreateAsync(
                request.FileId,
                operation,
                optionsJson,
                cancellationToken);

            if (job is null)
            {
                return NotFound();
            }

            return Accepted(ToResponse(job));
        }
        catch (JobDispatchException exception)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "The job could not be queued.",
                Detail = "The job was saved as failed because the message queue was unavailable.",
                Instance = Request.Path
            };
            problem.Extensions["jobId"] = exception.JobId;
            return StatusCode(StatusCodes.Status503ServiceUnavailable, problem);
        }
    }

    private static JobResponse ToResponse(ProcessingJob job)
    {
        return new JobResponse(
            job.Id,
            job.FileId,
            job.Operation,
            job.Status.ToString(),
            job.CreatedAt,
            job.StartedAt,
            job.CompletedAt,
            job.Status == JobStatus.Failed ? job.ErrorMessage : null,
            job.Status == JobStatus.Completed
                ? $"/jobs/{job.Id:D}/result"
                : null);
    }
}
