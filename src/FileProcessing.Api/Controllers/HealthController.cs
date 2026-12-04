using Microsoft.AspNetCore.Mvc;
using FileProcessing.Infrastructure;

namespace FileProcessing.Api.Controllers;

/// <summary>Exposes API and dependency health checks.</summary>
[ApiController]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    private readonly FileProcessingDependencyCheck _dependencyCheck;

    /// <summary>Creates a health controller for checking service dependencies.</summary>
    /// <param name="dependencyCheck">The dependency health checker.</param>
    public HealthController(FileProcessingDependencyCheck dependencyCheck)
    {
        _dependencyCheck = dependencyCheck;
    }

    /// <summary>Returns a basic API liveness response.</summary>
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new { status = "ok" });
    }

    /// <summary>Checks the database, local file storage, and RabbitMQ dependencies.</summary>
    /// <param name="cancellationToken">Token used to cancel the health check.</param>
    [HttpGet("dependencies")]
    public async Task<IActionResult> GetDependencies(CancellationToken cancellationToken)
    {
        var status = await _dependencyCheck.CheckAsync(cancellationToken);
        return status.Ready ? Ok(status) : StatusCode(StatusCodes.Status503ServiceUnavailable, status);
    }
}
