using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Nori.Api.Application;
using Nori.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Database: PostgreSQL (Npgsql) by default; explicit dev InMemory fallback only when enabled in config.
var useInMemory = string.Equals(builder.Configuration["Database:UseInMemoryFallback"], "true", StringComparison.OrdinalIgnoreCase);
builder.Services.AddDbContext<NoriDbContext>(options =>
{
    if (useInMemory)
    {
        options.UseInMemoryDatabase("NoriDevDb");
    }
    else
    {
        var conn = builder.Configuration.GetConnectionString("DefaultConnection")
                   ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection (PostgreSQL) is required.");
        options.UseNpgsql(conn);
    }
});

// JWT Authentication
var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET")
                ?? builder.Configuration["Jwt:Secret"]
                ?? JwtTokenService.DefaultDevKey;

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "Nori.Api",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "Nori.Web",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    });

builder.Services.AddAuthorization();

// Application & Infrastructure DI
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddHttpClient<IAiService, GeminiAiService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(120);
});
builder.Services.AddSingleton<IAppExecutionService, AppExecutionService>();
builder.Services.AddScoped<IEnterpriseUpgradeService, EnterpriseUpgradeService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// CORS for Nori React frontend
builder.Services.AddCors(options =>
{
    options.AddPolicy("NoriFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

if (useInMemory)
{
    app.Logger.LogWarning("Nori is running with Database:UseInMemoryFallback=true. Data will NOT persist across restarts. Configure PostgreSQL and set Database:UseInMemoryFallback=false for real persistence.");
}

// Centralized exception handling with explicit 503 for missing Gemini API credentials
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
        var ex = feature?.Error;

        if (ex is AiNotConfiguredException)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new
            {
                error = ex.Message,
                code = "AI_NOT_CONFIGURED",
                setupHint = "Set GEMINI_API_KEY in your environment or run: dotnet user-secrets set \"Gemini:ApiKey\" \"YOUR_KEY\" --project backend/Nori.Api"
            });
            return;
        }

        if (ex is InvalidOperationException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = ex.Message });
            return;
        }

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new
        {
            error = "An unexpected server error occurred.",
            traceId = context.TraceIdentifier
        });
    });
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("NoriFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy", app = "Nori.Api" }));

app.Run();
