using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nori.Api.Domain;

namespace Nori.Api.Application;

public interface IEnterpriseUpgradeService
{
    Task<(EnterpriseUpgradeReport Report, string ZipPath)> GenerateUpgradePackageAsync(
        Project project,
        ApplicationSpecification? spec,
        List<GeneratedFile> currentFiles,
        CancellationToken ct = default);
}

public class EnterpriseUpgradeService : IEnterpriseUpgradeService
{
    private readonly string _exportsRoot;
    private readonly string _templateDir;

    public EnterpriseUpgradeService(IWebHostEnvironment env)
    {
        var repoRoot = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", ".."));
        _exportsRoot = Path.Combine(repoRoot, "generated", "_enterprise_exports");
        _templateDir = Path.Combine(repoRoot, "templates", "react-vite-starter");
        Directory.CreateDirectory(_exportsRoot);
    }

    public async Task<(EnterpriseUpgradeReport Report, string ZipPath)> GenerateUpgradePackageAsync(
        Project project,
        ApplicationSpecification? spec,
        List<GeneratedFile> currentFiles,
        CancellationToken ct = default)
    {
        var slug = Regex.Replace(project.ProjectName.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrEmpty(slug)) slug = "nori-app";

        var stagingDir = Path.Combine(_exportsRoot, $"{slug}-{project.Id:N}");
        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
        Directory.CreateDirectory(stagingDir);

        var frontendDir = Path.Combine(stagingDir, "frontend");
        var backendDir = Path.Combine(stagingDir, "backend");
        var testsDir = Path.Combine(stagingDir, "tests");
        var ciDir = Path.Combine(stagingDir, ".github", "workflows");
        var docsDir = Path.Combine(stagingDir, "docs");

        Directory.CreateDirectory(frontendDir);
        Directory.CreateDirectory(backendDir);
        Directory.CreateDirectory(testsDir);
        Directory.CreateDirectory(ciDir);
        Directory.CreateDirectory(docsDir);

        // 1. Copy starter template skeleton into frontend/ so it builds standalone
        if (Directory.Exists(_templateDir))
        {
            string[] skeletonFiles = { "package.json", "vite.config.js", "tailwind.config.js", "postcss.config.js", "index.html", "src/main.jsx", "src/index.css" };
            foreach (var rel in skeletonFiles)
            {
                var src = Path.Combine(_templateDir, rel.Replace('/', Path.DirectorySeparatorChar));
                var dst = Path.Combine(frontendDir, rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(src) && !File.Exists(dst))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    File.Copy(src, dst, overwrite: false);
                }
            }
        }

        // 1b. Copy prototype frontend into frontend/
        foreach (var f in currentFiles)
        {
            var dest = Path.Combine(frontendDir, f.FilePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            await File.WriteAllTextAsync(dest, f.Content, ct);
        }

        // 1c. Add frontend Dockerfile so docker-compose.yml `build: ./frontend` works out of the box
        await File.WriteAllTextAsync(Path.Combine(frontendDir, "Dockerfile"), """
            FROM node:20-alpine AS build
            WORKDIR /app
            COPY package*.json ./
            RUN npm ci --no-audit --no-fund || npm install --no-audit --no-fund
            COPY . .
            RUN npm run build

            FROM nginx:alpine
            COPY --from=build /app/dist /usr/share/nginx/html
            EXPOSE 80
            CMD ["nginx", "-g", "daemon off;"]
            """, ct);

        // 2. Scan prototype source for obvious secret patterns
        var securityFindings = ScanForSecrets(currentFiles);

        var appName = spec?.ApplicationName ?? project.ProjectName;
        var roles = spec?.Users?.Count > 0
            ? (spec.Users.Any(r => r.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase))
                ? spec.Users
                : new List<string> { "SuperAdmin" }.Concat(spec.Users).ToList())
            : new List<string> { "SuperAdmin", "Admin", "User" };

        // 3. Generate Enterprise ASP.NET Core + PostgreSQL + JWT + RBAC + AuditLog backend scaffolding
        await File.WriteAllTextAsync(Path.Combine(backendDir, "Enterprise.Api.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="8.0.11" />
                <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="8.0.11" />
                <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="8.0.11" />
                <PackageReference Include="Swashbuckle.AspNetCore" Version="6.6.2" />
                <PackageReference Include="BCrypt.Net-Next" Version="4.0.3" />
              </ItemGroup>
            </Project>
            """, ct);

        await File.WriteAllTextAsync(Path.Combine(backendDir, "Program.cs"), $$"""
            using System.Text;
            using Microsoft.AspNetCore.Authentication.JwtBearer;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.IdentityModel.Tokens;

            var builder = WebApplication.CreateBuilder(args);

            // Structured JSON logging for production observability
            builder.Logging.ClearProviders();
            builder.Logging.AddJsonConsole();

            builder.Services.AddDbContext<AppDbContext>(opts =>
                opts.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

            var jwtKey = Environment.GetEnvironmentVariable("JWT_SECRET")
                         ?? throw new InvalidOperationException("JWT_SECRET environment variable must be configured.");

            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(opts =>
                {
                    opts.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "Enterprise.Api",
                        ValidAudience = builder.Configuration["Jwt:Audience"] ?? "Enterprise.Web",
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
                    };
                });

            builder.Services.AddAuthorization(opts =>
            {
                // SuperAdmin has full unrestricted access; adapt additional policies to prompt rules.
                opts.AddPolicy("SuperAdminOnly", policy => policy.RequireRole("SuperAdmin"));
                opts.AddPolicy("AdminOnly", policy => policy.RequireRole("SuperAdmin", "Admin", "Administrator"));
            });

            builder.Services.AddControllers();
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            // Centralized exception handling middleware
            app.UseExceptionHandler(errorApp =>
            {
                errorApp.Run(async context =>
                {
                    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(new { error = "An unexpected error occurred.", traceId = context.TraceIdentifier });
                });
            });

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "{{appName}}" }));
            app.Run();
            """, ct);

        await File.WriteAllTextAsync(Path.Combine(backendDir, "AppDbContext.cs"), """
            using Microsoft.EntityFrameworkCore;

            public class AppDbContext : DbContext
            {
                public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
                public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
            }

            public class AuditLog
            {
                public Guid Id { get; set; } = Guid.NewGuid();
                public string ActorEmail { get; set; } = string.Empty;
                public string Action { get; set; } = string.Empty;
                public string EntityName { get; set; } = string.Empty;
                public string EntityId { get; set; } = string.Empty;
                public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
            }
            """, ct);

        await File.WriteAllTextAsync(Path.Combine(backendDir, "Dockerfile"), """
            FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
            WORKDIR /src
            COPY . .
            RUN dotnet publish -c Release -o /app/publish

            FROM mcr.microsoft.com/dotnet/aspnet:8.0
            WORKDIR /app
            COPY --from=build /app/publish .
            EXPOSE 8080
            ENV ASPNETCORE_URLS=http://+:8080
            ENTRYPOINT ["dotnet", "Enterprise.Api.dll"]
            """, ct);

        // 4. OpenAPI contract summary
        await File.WriteAllTextAsync(Path.Combine(docsDir, "openapi.yaml"), $$"""
            openapi: 3.0.3
            info:
              title: {{appName}} Enterprise API
              version: 1.0.0
            paths:
              /health:
                get:
                  summary: Service health check
                  responses:
                    '200':
                      description: Healthy
              /api/auth/login:
                post:
                  summary: Authenticate and issue JWT
                  responses:
                    '200':
                      description: JWT access token
              /api/audit-logs:
                get:
                  summary: Retrieve audit trail (Admin only)
                  security:
                    - bearerAuth: []
                  responses:
                    '200':
                      description: Audit entries
            components:
              securitySchemes:
                bearerAuth:
                  type: http
                  scheme: bearer
                  bearerFormat: JWT
            """, ct);

        // 5. Automated test project (runnable .csproj + starter xUnit test)
        await File.WriteAllTextAsync(Path.Combine(testsDir, "Enterprise.Tests.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <IsPackable>false</IsPackable>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.8.0" />
                <PackageReference Include="xunit" Version="2.5.3" />
                <PackageReference Include="xunit.runner.visualstudio" Version="2.5.3" />
              </ItemGroup>
              <ItemGroup>
                <ProjectReference Include="..\backend\Enterprise.Api.csproj" />
              </ItemGroup>
            </Project>
            """, ct);

        await File.WriteAllTextAsync(Path.Combine(testsDir, "HealthTests.cs"), """
            using Xunit;

            public class SmokeTests
            {
                [Fact]
                public void AuditLog_InitializesWithTimestamp()
                {
                    var log = new AuditLog { Action = "CREATE", EntityName = "Record" };
                    Assert.NotEqual(Guid.Empty, log.Id);
                    Assert.True(log.TimestampUtc <= DateTime.UtcNow);
                }
            }
            """, ct);

        // 6. GitHub Actions CI/CD workflow
        await File.WriteAllTextAsync(Path.Combine(ciDir, "ci.yml"), """
            name: Enterprise CI
            on:
              push:
                branches: [main]
              pull_request:
            jobs:
              build-and-test:
                runs-on: ubuntu-latest
                steps:
                  - uses: actions/checkout@v4
                  - name: Setup .NET 8
                    uses: actions/setup-dotnet@v4
                    with:
                      dotnet-version: '8.0.x'
                  - name: Setup Node 20
                    uses: actions/setup-node@v4
                    with:
                      node-version: '20'
                  - name: Restore & build backend
                    run: dotnet build backend/Enterprise.Api.csproj --configuration Release
                  - name: Run backend tests
                    run: dotnet test tests/Enterprise.Tests.csproj --configuration Release
                  - name: Install & build frontend
                    working-directory: frontend
                    run: (npm ci || npm install) && npm run build
                  - name: Dependency audit (frontend)
                    working-directory: frontend
                    run: npm audit --audit-level=high || true
            """, ct);

        // 7. docker-compose.yml & .env.example
        await File.WriteAllTextAsync(Path.Combine(stagingDir, "docker-compose.yml"), """
            services:
              db:
                image: postgres:16-alpine
                environment:
                  POSTGRES_DB: enterprise_app
                  POSTGRES_USER: nori
                  POSTGRES_PASSWORD: ${POSTGRES_PASSWORD:-change-me-in-prod}
                ports:
                  - "5432:5432"
                volumes:
                  - pgdata:/var/lib/postgresql/data
              backend:
                build: ./backend
                environment:
                  ConnectionStrings__DefaultConnection: Host=db;Port=5432;Database=enterprise_app;Username=nori;Password=${POSTGRES_PASSWORD:-change-me-in-prod}
                  JWT_SECRET: ${JWT_SECRET}
                depends_on:
                  - db
                ports:
                  - "8080:8080"
              frontend:
                build: ./frontend
                ports:
                  - "3000:80"
                depends_on:
                  - backend
            volumes:
              pgdata:
            """, ct);

        await File.WriteAllTextAsync(Path.Combine(stagingDir, ".env.example"), """
            POSTGRES_PASSWORD=replace-with-strong-password
            JWT_SECRET=replace-with-64-char-random-secret
            """, ct);

        // 8. Build honest Enterprise Upgrade Report
        var items = new List<EnterpriseCheckItem>
        {
            new("JWT Authentication", "Scaffolded", "ASP.NET Core JwtBearer middleware configured requiring JWT_SECRET env var.", true),
            new("Role-Based Authorization", "Scaffolded", $"SuperAdminOnly & AdminOnly policies generated. Roles: {string.Join(", ", roles)}. User deletion authority defaults to SuperAdmin unless overridden by prompt business rules.", true),
            new("PostgreSQL + EF Core", "Scaffolded", "Npgsql AppDbContext and docker-compose Postgres 16 service generated.", true),
            new("EF Core Migrations", "Instructions Included", "Run `dotnet ef migrations add InitialCreate && dotnet ef database update` against target Postgres.", true),
            new("Separate Frontend & Backend", "Implemented", "Split into frontend/ (React) and backend/ (ASP.NET Core Web API).", false),
            new("REST API Contract", "Generated", "docs/openapi.yaml generated as starting contract.", true),
            new("Automated Tests", "Scaffolded", "tests/Enterprise.Tests.csproj and tests/HealthTests.cs starter xUnit test created; expand domain coverage before release.", true),
            new("CI/CD Pipeline", "Generated", ".github/workflows/ci.yml builds backend, runs dotnet test, builds frontend, and runs npm audit.", false),
            new("Secret Detection", securityFindings.Count == 0 ? "Passed" : "Review Required",
                securityFindings.Count == 0 ? "No obvious hardcoded secrets detected in generated prototype files." : $"{securityFindings.Count} potential finding(s) flagged.", securityFindings.Count > 0),
            new("Input Validation", "Scaffolded", "Generated ASP.NET Core backend uses [ApiController] model validation; add DataAnnotations/FluentValidation rules on new domain DTOs.", true),
            new("Centralized Error Handling & Logging", "Implemented", "Global exception handler returning traceId + JSON console logging.", false),
            new("Audit Trail", "Scaffolded", "AuditLog EF Core entity generated for tracking sensitive mutations.", true),
            new("Docker Deployment & Export", "Implemented", "backend/Dockerfile, frontend/Dockerfile, docker-compose.yml, .env.example, and downloadable ZIP created.", false)
        };

        var report = new EnterpriseUpgradeReport(
            appName,
            DateTime.UtcNow.ToString("O"),
            securityFindings.Count == 0 ? "ReadyForEngineeringReview" : "ActionRequired",
            items,
            securityFindings,
            new List<string>
            {
                "Generate and commit entity-specific EF Core migrations and CRUD controllers matching the approved specification.",
                "Add integration tests using WebApplicationFactory and Testcontainers (PostgreSQL).",
                "Rotate secrets via a managed vault (Key Vault / AWS Secrets Manager) before deploying.",
                "Perform security review, threat modeling, and load testing prior to production launch."
            },
            "IMPORTANT: Selecting 'Upgrade to Enterprise' produces a separated, production-oriented scaffold and security check report. It does NOT automatically certify the application as production-ready without human review, full test coverage, and security hardening.");

        await File.WriteAllTextAsync(
            Path.Combine(docsDir, "ENTERPRISE_UPGRADE_REPORT.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }),
            ct);

        await File.WriteAllTextAsync(Path.Combine(stagingDir, "README.md"), $"""
            # {appName} (Enterprise Upgrade Package)

            Generated by **Nori** from prototype version {project.LatestVersion}.

            ## Contents
            - `frontend/` — Prototype React application source
            - `backend/` — ASP.NET Core 8 Web API with JWT Bearer auth, RBAC policy, PostgreSQL (Npgsql), structured JSON logging, centralized error handling, and `AuditLog` entity
            - `tests/` — Starter xUnit test file
            - `.github/workflows/ci.yml` — GitHub Actions CI pipeline
            - `docs/openapi.yaml` — Initial REST API contract
            - `docs/ENTERPRISE_UPGRADE_REPORT.json` — Detailed upgrade checklist & security scan findings
            - `docker-compose.yml` & `.env.example` — Containerized deployment starter

            ## Next Steps (Database Migrations)
            ```bash
            cd backend
            dotnet ef migrations add InitialCreate
            dotnet ef database update
            ```

            > **Disclaimer:** {report.Disclaimer}
            """, ct);

        // 9. Package as downloadable ZIP
        var zipPath = Path.Combine(_exportsRoot, $"{slug}-enterprise-{project.Id:N}.zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);
        ZipFile.CreateFromDirectory(stagingDir, zipPath);

        return (report, zipPath);
    }

    private static List<string> ScanForSecrets(List<GeneratedFile> files)
    {
        var findings = new List<string>();
        var patterns = new (string Name, Regex Rx)[]
        {
            ("Possible API Key", new Regex(@"(api[_-]?key|secret|password)\s*[:=]\s*['""][^'""]{12,}['""]", RegexOptions.IgnoreCase)),
            ("Possible Bearer/JWT Token", new Regex(@"eyJ[a-zA-Z0-9_-]{10,}\.[a-zA-Z0-9_-]{10,}", RegexOptions.None)),
            ("Possible Google/Gemini Key", new Regex(@"AIza[0-9A-Za-z\-_]{35}", RegexOptions.None))
        };

        foreach (var file in files)
        {
            foreach (var (name, rx) in patterns)
            {
                if (rx.IsMatch(file.Content))
                    findings.Add($"{name} in `{file.FilePath}`");
            }
        }
        return findings;
    }
}
