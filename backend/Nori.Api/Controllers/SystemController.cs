using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Nori.Api.Application;
using Nori.Api.Infrastructure;

namespace Nori.Api.Controllers;

[ApiController]
[Route("api/system")]
public class SystemController : ControllerBase
{
    private const string StatusCacheKey = "nori:system:status";
    private readonly IAiService _ai;
    private readonly IAppExecutionService _exec;
    private readonly IConfiguration _config;
    private readonly IMemoryCache _cache;

    public SystemController(IAiService ai, IAppExecutionService exec, IConfiguration config, IMemoryCache cache)
    {
        _ai = ai;
        _exec = exec;
        _config = config;
        _cache = cache;
    }

    [HttpGet("status")]
    public ActionResult<SystemStatusDto> Status()
    {
        var dto = _cache.GetOrCreate(StatusCacheKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            var useInMemory = string.Equals(_config["Database:UseInMemoryFallback"], "true", StringComparison.OrdinalIgnoreCase);
            return new SystemStatusDto(
                AppName: "Nori",
                AiConfigured: _ai.IsConfigured,
                AiProvider: "Google Gemini",
                AiModel: _ai.Model,
                DatabaseProvider: useInMemory ? "EF InMemory (Dev Fallback — configure Postgres for persistence)" : "PostgreSQL (Npgsql)",
                DockerAvailable: _exec.DockerAvailable,
                ExecutionMode: _exec.ExecutionMode);
        })!;

        return Ok(dto);
    }
}
