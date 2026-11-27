using Microsoft.AspNetCore.Mvc;
using FileProcessing.Infrastructure;

namespace FileProcessing.Api.Controllers;

[ApiController]
[Route("health")]
public sealed class HealthController(FileProcessingDependencyCheck dependencyCheck) : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new { status = "ok" });
    }

    [HttpGet("dependencies")]
    public async Task<IActionResult> GetDependencies(CancellationToken cancellationToken)
    {
        var status = await dependencyCheck.CheckAsync(cancellationToken);
        return status.Ready ? Ok(status) : StatusCode(StatusCodes.Status503ServiceUnavailable, status);
    }
}
