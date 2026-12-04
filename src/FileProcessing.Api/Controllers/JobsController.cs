using System.Text.Json;
using FileProcessing.Api.Models;
using FileProcessing.Application;
using FileProcessing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace FileProcessing.Api.Controllers;

/// <summary>Creates asynchronous file-processing jobs.</summary>
[ApiController]
[Route("jobs")]
public sealed class JobsController(IJobService jobService) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

        if (!string.Equals(request.Operation, "thumbnail", StringComparison.OrdinalIgnoreCase))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The requested operation is not supported.",
                detail: "The supported operation is 'thumbnail'.");
        }

        var options = request.Options ?? new ThumbnailOptionsRequest();
        var optionsJson = JsonSerializer.Serialize(options, JsonOptions);

        try
        {
            var job = await jobService.CreateAsync(
                request.FileId,
                "thumbnail",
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
            job.CreatedAt);
    }
}
