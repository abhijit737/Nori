using Microsoft.AspNetCore.Mvc;
using Nori.Api.Application;
using Nori.Api.Infrastructure;

namespace Nori.Api.Controllers;

[ApiController]
[Route("api/system")]
public class SystemController : ControllerBase
{
    private readonly IAiService _ai;
    private readonly IAppExecutionService _exec;
    private readonly IConfiguration _config;

    public SystemController(IAiService ai, IAppExecutionService exec, IConfiguration config)
    {
        _ai = ai;
        _exec = exec;
        _config = config;
    }

    [HttpGet("status")]
    public ActionResult<SystemStatusDto> Status()
    {
        var useInMemory = string.Equals(_config["Database:UseInMemoryFallback"], "true", StringComparison.OrdinalIgnoreCase);
        return Ok(new SystemStatusDto(
            AppName: "Nori",
            AiConfigured: _ai.IsConfigured,
            AiProvider: "Google Gemini",
            AiModel: _ai.Model,
            DatabaseProvider: useInMemory ? "EF InMemory (Dev Fallback — configure Postgres for persistence)" : "PostgreSQL (Npgsql)",
            DockerAvailable: _exec.DockerAvailable,
            ExecutionMode: _exec.ExecutionMode));
    }
}
