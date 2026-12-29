using System.IO.Compression;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Nori.Api.Application;
using Nori.Api.Controllers;
using Nori.Api.Domain;
using Nori.Api.Infrastructure;

namespace Nori.Api.Tests;

public class PathSecurityTests
{
    [Theory]
    [InlineData("src/App.jsx", "src/App.jsx")]
    [InlineData("src\\components\\Table.jsx", "src/components/Table.jsx")]
    [InlineData("/index.html", "index.html")]
    [InlineData("Dockerfile", "Dockerfile")]
    public void TryNormalizeRelativePath_AcceptsSafePaths(string input, string expected)
    {
        Assert.True(PathSecurity.TryNormalizeRelativePath(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("../secrets.json")]
    [InlineData("src/../../appsettings.json")]
    [InlineData("C:\\Windows\\System32\\cmd.exe")]
    [InlineData("node_modules/pkg/index.js")]
    [InlineData("malware.exe")]
    [InlineData("")]
    public void TryNormalizeRelativePath_RejectsUnsafePaths(string input)
    {
        Assert.False(PathSecurity.TryNormalizeRelativePath(input, out _));
    }
}

public class JwtTokenServiceTests
{
    [Fact]
    public void CreateToken_IncludesExpectedClaims()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "Nori.Test",
                ["Jwt:Audience"] = "Nori.Web"
            })
            .Build();

        var svc = new JwtTokenService(config);
        var user = new User { Name = "Alice", Email = "alice@nori.local", Role = "Admin" };

        var tokenStr = svc.CreateToken(user);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokenStr);

        Assert.Equal("Nori.Test", jwt.Issuer);
        Assert.Contains(jwt.Claims, c => c.Type == JwtRegisteredClaimNames.Email && c.Value == "alice@nori.local");
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Admin");
    }
}

public class GlobalExceptionMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_Returns503ForMissingGeminiKey()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        var mw = new GlobalExceptionMiddleware(
            _ => throw new AiNotConfiguredException(),
            NullLogger<GlobalExceptionMiddleware>.Instance);

        await mw.InvokeAsync(ctx);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        Assert.Equal("AI_NOT_CONFIGURED", doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task InvokeAsync_DoesNotLeakInternalExceptionMessage()
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        var mw = new GlobalExceptionMiddleware(
            _ => throw new Exception("SENSITIVE_DB_PASSWORD_LEAK"),
            NullLogger<GlobalExceptionMiddleware>.Instance);

        await mw.InvokeAsync(ctx);

        Assert.Equal(StatusCodes.Status500InternalServerError, ctx.Response.StatusCode);
        ctx.Response.Body.Position = 0;
        var body = await new StreamReader(ctx.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("SENSITIVE_DB_PASSWORD_LEAK", body);
    }
}

public class WorkflowControllerQueryTests
{
    [Fact]
    public async Task ListProjects_FiltersAndPaginatesCorrectly()
    {
        var opts = new DbContextOptionsBuilder<NoriDbContext>()
            .UseInMemoryDatabase($"NoriTest_{Guid.NewGuid():N}")
            .Options;

        await using var db = new NoriDbContext(opts);
        db.Projects.AddRange(
            new Project { ProjectName = "Employee Tracker", Description = "HR app", Status = "Built" },
            new Project { ProjectName = "Inventory Portal", Description = "Warehouse", Status = "Draft" },
            new Project { ProjectName = "Employee Leave", Description = "Leave requests", Status = "Built" }
        );
        await db.SaveChangesAsync();

        var controller = new WorkflowController(
            db,
            ai: null!,
            exec: null!,
            enterprise: null!,
            NullLogger<WorkflowController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.ListProjects(search: "employee", status: "Built", page: 1, pageSize: 1, sortDir: "desc");
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var items = Assert.IsType<List<ProjectSummaryDto>>(ok.Value);

        Assert.Single(items);
        Assert.Equal("2", controller.Response.Headers["X-Total-Count"]);
    }
}

public class EnterpriseUpgradeServiceTests
{
    private sealed class FakeEnv : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Nori.Api";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task GenerateUpgradePackage_IncludesFrontendDockerfileTestsAndInputValidation()
    {
        var tempRepo = Path.Combine(Path.GetTempPath(), $"nori-ent-test-{Guid.NewGuid():N}");
        var fakeContentRoot = Path.Combine(tempRepo, "backend", "Nori.Api");
        Directory.CreateDirectory(fakeContentRoot);
        try
        {
            var svc = new EnterpriseUpgradeService(new FakeEnv { ContentRootPath = fakeContentRoot });
            var project = new Project { ProjectName = "Employee App", LatestVersion = 1 };
            var files = new List<GeneratedFile>
            {
                new() { FilePath = "src/App.jsx", Content = "export default function App(){ return null }" }
            };

            var (report, zipPath) = await svc.GenerateUpgradePackageAsync(project, null, files);

            Assert.Contains(report.Items, i => i.Area == "Input Validation");
            Assert.True(File.Exists(zipPath));

            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries.Select(e => e.FullName.Replace('\\', '/')).ToHashSet();
            Assert.Contains("frontend/Dockerfile", entries);
            Assert.Contains("backend/Dockerfile", entries);
            Assert.Contains("tests/Enterprise.Tests.csproj", entries);
            Assert.Contains("docs/openapi.yaml", entries);
            Assert.Contains(".github/workflows/ci.yml", entries);
        }
        finally
        {
            if (Directory.Exists(tempRepo)) Directory.Delete(tempRepo, true);
        }
    }
}
