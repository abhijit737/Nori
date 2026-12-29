using System.Diagnostics;
using Nori.Api.Infrastructure;

namespace Nori.Api.Infrastructure;

/// <summary>
/// Global exception-handling middleware that guarantees consistent JSON error responses
/// and never leaks internal stack traces to API consumers.
/// </summary>
public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (AiNotConfiguredException ex)
        {
            _logger.LogWarning("AI request rejected because Gemini API key is not configured. TraceId={TraceId}", context.TraceIdentifier);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                error = ex.Message,
                code = "AI_NOT_CONFIGURED",
                setupHint = "Set GEMINI_API_KEY in your environment or run: dotnet user-secrets set \"Gemini:ApiKey\" \"YOUR_KEY\" --project backend/Nori.Api",
                traceId = context.TraceIdentifier
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Validation/domain error. TraceId={TraceId}", context.TraceIdentifier);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                error = ex.Message,
                traceId = context.TraceIdentifier
            });
        }
        catch (OperationCanceledException)
        {
            // Client disconnected or canceled the request; avoid noisy 500 logs.
            if (!context.Response.HasStarted)
                context.Response.StatusCode = 499;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception on {Method} {Path}. TraceId={TraceId}",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "An unexpected server error occurred.",
                    traceId = context.TraceIdentifier
                });
            }
        }
    }
}

/// <summary>
/// Measures request latency, attaches a Server-Timing header, and logs slow endpoints (>500ms).
/// </summary>
public class RequestTimingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestTimingMiddleware> _logger;
    private const long SlowThresholdMs = 500;

    public RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var sw = Stopwatch.StartNew();
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["Server-Timing"] = $"app;dur={sw.ElapsedMilliseconds}";
            return Task.CompletedTask;
        });

        await _next(context);
        sw.Stop();

        if (sw.ElapsedMilliseconds >= SlowThresholdMs)
        {
            _logger.LogWarning("Slow API request: {Method} {Path} responded {StatusCode} in {ElapsedMs}ms",
                context.Request.Method, context.Request.Path, context.Response.StatusCode, sw.ElapsedMilliseconds);
        }
        else
        {
            _logger.LogInformation("{Method} {Path} responded {StatusCode} in {ElapsedMs}ms",
                context.Request.Method, context.Request.Path, context.Response.StatusCode, sw.ElapsedMilliseconds);
        }
    }
}
