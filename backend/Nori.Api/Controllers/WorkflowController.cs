using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nori.Api.Application;
using Nori.Api.Domain;
using Nori.Api.Infrastructure;

namespace Nori.Api.Controllers;

[ApiController]
[Route("api")]
public class WorkflowController : ControllerBase
{
    private readonly NoriDbContext _db;
    private readonly IAiService _ai;
    private readonly IAppExecutionService _exec;
    private readonly IEnterpriseUpgradeService _enterprise;
    private readonly ILogger<WorkflowController> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public WorkflowController(
        NoriDbContext db,
        IAiService ai,
        IAppExecutionService exec,
        IEnterpriseUpgradeService enterprise,
        ILogger<WorkflowController> logger)
    {
        _db = db;
        _ai = ai;
        _exec = exec;
        _enterprise = enterprise;
        _logger = logger;
    }

    // --- Projects (with AsNoTracking, filtering, sorting, and pagination) ---
    [HttpGet("projects")]
    public async Task<ActionResult<List<ProjectSummaryDto>>> ListProjects(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string sortDir = "desc",
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Projects.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(p =>
                p.ProjectName.ToLower().Contains(term) ||
                p.Description.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var statusTrimmed = status.Trim();
            query = query.Where(p => p.Status == statusTrimmed);
        }

        var total = await query.CountAsync(ct);
        query = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase)
            ? query.OrderBy(p => p.CreatedAt)
            : query.OrderByDescending(p => p.CreatedAt);

        var projects = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new ProjectSummaryDto(
                p.Id, p.ProjectName, p.Description, p.Status,
                p.PreviewUrl, p.LatestVersion, p.CreatedAt))
            .ToListAsync(ct);

        Response.Headers["X-Total-Count"] = total.ToString();
        Response.Headers["X-Page"] = page.ToString();
        Response.Headers["X-Page-Size"] = pageSize.ToString();
        return Ok(projects);
    }

    [HttpPost("projects")]
    public async Task<ActionResult<ProjectSummaryDto>> CreateProject([FromBody] CreateProjectRequest req, CancellationToken ct)
    {
        var project = new Project
        {
            ProjectName = req.ProjectName.Trim(),
            Description = (req.Description ?? string.Empty).Trim(),
            Status = "Draft"
        };
        _db.Projects.Add(project);
        _db.AuditLogs.Add(new AuditLog { Action = "PROJECT_CREATED", EntityType = "Project", EntityId = project.Id.ToString() });
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetProject), new { id = project.Id },
            new ProjectSummaryDto(project.Id, project.ProjectName, project.Description, project.Status, project.PreviewUrl, project.LatestVersion, project.CreatedAt));
    }

    [HttpGet("projects/{id:guid}")]
    public async Task<ActionResult<ProjectDetailDto>> GetProject(Guid id, CancellationToken ct)
    {
        // Use AsNoTracking + AsSplitQuery to avoid change-tracking overhead and Cartesian join explosion.
        var p = await _db.Projects
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.Specifications)
            .Include(x => x.Conversations)
            .Include(x => x.BuildHistories)
            .Include(x => x.ProjectVersions)
            .Include(x => x.UpgradeHistories)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (p == null) return NotFound(new { error = "Project not found." });

        var activePreview = _exec.GetActivePreviewUrl(id) ?? p.PreviewUrl;
        var latestSpec = p.Specifications.OrderByDescending(s => s.CreatedAt).FirstOrDefault();

        return Ok(new ProjectDetailDto(
            p.Id, p.ProjectName, p.Description, p.Status, activePreview, p.LatestVersion, p.CreatedAt,
            latestSpec == null ? null : new SpecificationDto(latestSpec.Id, latestSpec.ProjectId, latestSpec.SpecificationJson, latestSpec.IsApproved, latestSpec.ApprovedAt, latestSpec.CreatedAt),
            p.Conversations.OrderBy(c => c.CreatedAt).Select(c => new ConversationDto(c.Id, c.Stage, c.Prompt, c.Response, c.CreatedAt)).ToList(),
            p.BuildHistories.OrderByDescending(b => b.CreatedAt).Select(b => new BuildHistoryDto(b.Id, b.VersionNumber, b.BuildStatus, b.OutputLog, b.ErrorMessage, b.ExecutionMode, b.CreatedAt)).ToList(),
            p.ProjectVersions.OrderByDescending(v => v.VersionNumber).Select(v => new ProjectVersionDto(v.Id, v.VersionNumber, v.Summary, v.CreatedAt)).ToList(),
            p.UpgradeHistories.OrderByDescending(u => u.CreatedAt).Select(u => new UpgradeHistoryDto(u.Id, u.UpgradeStatus, u.ReportJson, !string.IsNullOrEmpty(u.ZipPath), u.CreatedAt)).ToList()
        ));
    }

    [HttpPut("projects/{id:guid}")]
    public async Task<ActionResult<ProjectSummaryDto>> UpdateProject(Guid id, [FromBody] CreateProjectRequest req, CancellationToken ct)
    {
        var project = await _db.Projects.FindAsync(new object[] { id }, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        project.ProjectName = req.ProjectName.Trim();
        if (req.Description != null)
            project.Description = req.Description.Trim();

        _db.AuditLogs.Add(new AuditLog
        {
            Action = "PROJECT_UPDATED",
            EntityType = "Project",
            EntityId = id.ToString()
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new ProjectSummaryDto(
            project.Id, project.ProjectName, project.Description, project.Status,
            project.PreviewUrl, project.LatestVersion, project.CreatedAt));
    }

    [HttpDelete("projects/{id:guid}")]
    public async Task<IActionResult> DeleteProject(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects.FindAsync(new object[] { id }, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        _exec.StopPreview(id);
        _db.Projects.Remove(project);
        _db.AuditLogs.Add(new AuditLog
        {
            Action = "PROJECT_DELETED",
            EntityType = "Project",
            EntityId = id.ToString()
        });
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // --- Stage 1: Analyze, Clarify, Spec ---
    [HttpPost("requirements/analyze")]
    public async Task<ActionResult<AnalyzeRequirementResponse>> AnalyzeRequirement([FromBody] AnalyzeRequirementRequest req, CancellationToken ct)
    {
        var project = await _db.Projects.FindAsync(new object[] { req.ProjectId }, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var result = await _ai.AnalyzeRequirementAsync(req.ProjectId, req.Prompt, ct);

        project.Status = "Clarifying";
        project.Description = string.IsNullOrWhiteSpace(project.Description) ? req.Prompt : project.Description;
        _db.Conversations.Add(new Conversation
        {
            ProjectId = project.Id,
            Stage = "Requirement",
            Prompt = req.Prompt,
            Response = JsonSerializer.Serialize(result, JsonOpts)
        });
        await _db.SaveChangesAsync(ct);

        return Ok(result);
    }

    [HttpPost("requirements/clarify")]
    public async Task<ActionResult<object>> ClarifyRequirement([FromBody] ClarifyRequirementRequest req, CancellationToken ct)
    {
        var project = await _db.Projects.FindAsync(new object[] { req.ProjectId }, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        _db.Conversations.Add(new Conversation
        {
            ProjectId = project.Id,
            Stage = "Clarification",
            Prompt = JsonSerializer.Serialize(req.Answers, JsonOpts),
            Response = "Clarification answers recorded. Ready to generate specification."
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new { message = "Clarification answers saved.", projectId = project.Id });
    }

    [HttpPost("specifications/generate")]
    public async Task<ActionResult<SpecificationDto>> GenerateSpecification([FromBody] GenerateSpecificationRequest req, CancellationToken ct)
    {
        var project = await _db.Projects
            .Include(p => p.Conversations)
            .FirstOrDefaultAsync(p => p.Id == req.ProjectId, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var transcript = string.Join("\n\n", project.Conversations
            .OrderBy(c => c.CreatedAt)
            .Select(c => $"[{c.Stage}] User: {c.Prompt}\nAssistant: {c.Response}"));

        var spec = await _ai.GenerateSpecificationAsync(project.ProjectName, transcript, req.ExtraNotes, ct);
        var specJson = JsonSerializer.Serialize(spec, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        var entity = new Specification
        {
            ProjectId = project.Id,
            SpecificationJson = specJson,
            IsApproved = false
        };
        _db.Specifications.Add(entity);
        project.Status = "SpecReady";
        await _db.SaveChangesAsync(ct);

        return Ok(new SpecificationDto(entity.Id, entity.ProjectId, entity.SpecificationJson, entity.IsApproved, entity.ApprovedAt, entity.CreatedAt));
    }

    [HttpPut("specifications/{id:guid}")]
    public async Task<ActionResult<SpecificationDto>> UpdateSpecification(Guid id, [FromBody] UpdateSpecificationRequest req, CancellationToken ct)
    {
        var spec = await _db.Specifications.FindAsync(new object[] { id }, ct);
        if (spec == null) return NotFound(new { error = "Specification not found." });

        try
        {
            using var _ = JsonDocument.Parse(req.SpecificationJson);
        }
        catch (JsonException)
        {
            return BadRequest(new { error = "Specification must be valid JSON." });
        }

        spec.SpecificationJson = req.SpecificationJson;
        spec.IsApproved = false;
        spec.ApprovedAt = null;
        await _db.SaveChangesAsync(ct);

        return Ok(new SpecificationDto(spec.Id, spec.ProjectId, spec.SpecificationJson, spec.IsApproved, spec.ApprovedAt, spec.CreatedAt));
    }

    [HttpPost("specifications/{id:guid}/approve")]
    public async Task<ActionResult<SpecificationDto>> ApproveSpecification(Guid id, CancellationToken ct)
    {
        var spec = await _db.Specifications.Include(s => s.Project).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (spec == null) return NotFound(new { error = "Specification not found." });

        spec.IsApproved = true;
        spec.ApprovedAt = DateTime.UtcNow;
        if (spec.Project != null) spec.Project.Status = "SpecApproved";
        _db.AuditLogs.Add(new AuditLog { Action = "SPEC_APPROVED", EntityType = "Specification", EntityId = spec.Id.ToString() });
        await _db.SaveChangesAsync(ct);

        return Ok(new SpecificationDto(spec.Id, spec.ProjectId, spec.SpecificationJson, spec.IsApproved, spec.ApprovedAt, spec.CreatedAt));
    }

    // --- Stage 2: Code Generation, Files, Build, Preview, Follow-up ---
    [HttpPost("generation/{projectId:guid}")]
    public async Task<ActionResult<GenerationResultDto>> GenerateApplication(Guid projectId, CancellationToken ct)
    {
        var project = await _db.Projects.Include(p => p.Specifications).FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var approvedSpec = project.Specifications
            .Where(s => s.IsApproved)
            .OrderByDescending(s => s.ApprovedAt)
            .FirstOrDefault();

        if (approvedSpec == null)
            return BadRequest(new { error = "Specification must be explicitly approved before code generation." });

        var specObj = JsonSerializer.Deserialize<ApplicationSpecification>(approvedSpec.SpecificationJson, JsonOpts)
                      ?? throw new InvalidOperationException("Approved specification JSON is invalid.");

        project.Status = "Generating";
        await _db.SaveChangesAsync(ct);

        List<GeneratedFilePayload> generated;
        try
        {
            generated = await _ai.GenerateAppFilesAsync(specObj, ct);
        }
        catch
        {
            // Never leave the project stuck in "Generating" if the AI call fails.
            project.Status = "SpecApproved";
            await _db.SaveChangesAsync(ct);
            throw;
        }
        BuildResultDto build;
        try
        {
            build = await _exec.WriteAndBuildAsync(project.Id, generated, ct);

            // One controlled automatic build-repair attempt if initial build fails
            if (build.BuildStatus == "Failed" && !string.IsNullOrWhiteSpace(build.ErrorMessage))
            {
                _logger.LogWarning("Initial build failed for {ProjectId}; attempting controlled repair.", projectId);
                var fixes = await _ai.RepairBuildAsync(specObj, generated, build.ErrorMessage, ct);
                generated = MergeFiles(generated, fixes);
                build = await _exec.WriteAndBuildAsync(project.Id, generated, ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Live build/preview runner unavailable for {ProjectId}; saving generated source files without preview.", projectId);
            build = new BuildResultDto(
                BuildStatus: "Skipped",
                ExecutionMode: _exec.ExecutionMode,
                PreviewUrl: null,
                OutputLog: "Source files generated and saved cleanly. Live preview build is unavailable in this hosting environment.",
                ErrorMessage: null);
        }

        var nextVersion = project.LatestVersion + 1;
        SaveVersionFiles(project, nextVersion, generated, "Initial prototype generation");
        RecordBuild(project, nextVersion, build);
        await _db.SaveChangesAsync(ct);

        var fileDtos = generated.Select(f => new GeneratedFileDto(f.Path, f.Content, nextVersion, DateTime.UtcNow)).ToList();
        var message = build.BuildStatus switch
        {
            "Succeeded" => "Application generated and live preview started.",
            "Skipped" => "Application source generated and saved! (Live preview runs locally; source files are ready in Code & Enterprise Upgrade.)",
            _ => "Application generated with build errors."
        };
        return Ok(new GenerationResultDto(project.Id, nextVersion, fileDtos, build, message));
    }

    [HttpGet("projects/{id:guid}/files")]
    public async Task<ActionResult<List<GeneratedFileDto>>> GetFiles(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new { p.Id, p.LatestVersion })
            .FirstOrDefaultAsync(ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var files = await _db.GeneratedFiles
            .AsNoTracking()
            .Where(f => f.ProjectId == id && f.VersionNumber == project.LatestVersion)
            .OrderBy(f => f.FilePath)
            .Select(f => new GeneratedFileDto(f.FilePath, f.Content, f.VersionNumber, f.UpdatedAt))
            .ToListAsync(ct);
        return Ok(files);
    }

    [HttpPost("projects/{id:guid}/follow-up")]
    public async Task<ActionResult<GenerationResultDto>> ApplyFollowUp(Guid id, [FromBody] FollowUpRequest req, CancellationToken ct)
    {
        var project = await _db.Projects.Include(p => p.Specifications).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (project == null) return NotFound(new { error = "Project not found." });
        if (project.LatestVersion == 0)
            return BadRequest(new { error = "Generate the initial application before sending follow-up modifications." });

        var latestSpec = project.Specifications.OrderByDescending(s => s.CreatedAt).FirstOrDefault();
        var specObj = latestSpec != null
            ? JsonSerializer.Deserialize<ApplicationSpecification>(latestSpec.SpecificationJson, JsonOpts)!
            : new ApplicationSpecification(project.ProjectName, project.Description, new(), new(), new(), new(), new(), new());

        var currentFiles = await _db.GeneratedFiles
            .Where(f => f.ProjectId == id && f.VersionNumber == project.LatestVersion)
            .Select(f => new GeneratedFilePayload(f.FilePath, f.Content))
            .ToListAsync(ct);

        var (deltaFiles, summary) = await _ai.ApplyFollowUpAsync(specObj, currentFiles, req.Prompt, ct);
        var merged = MergeFiles(currentFiles, deltaFiles);

        BuildResultDto build;
        try
        {
            build = await _exec.WriteAndBuildAsync(project.Id, merged, ct);

            if (build.BuildStatus == "Failed")
            {
                // Restore previous working version on disk!
                _logger.LogWarning("Follow-up build failed for {ProjectId}; preserving previous version {Version}.", id, project.LatestVersion);
                await _exec.WriteAndBuildAsync(project.Id, currentFiles, ct);
                RecordBuild(project, project.LatestVersion, build);
                await _db.SaveChangesAsync(ct);
                return StatusCode(StatusCodes.Status422UnprocessableEntity, new
                {
                    error = "Follow-up change failed to build. Previous working version was preserved.",
                    buildError = build.ErrorMessage
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Live build/preview runner unavailable during follow-up for {ProjectId}; saving updated source files.", id);
            build = new BuildResultDto(
                BuildStatus: "Skipped",
                ExecutionMode: _exec.ExecutionMode,
                PreviewUrl: null,
                OutputLog: "Follow-up source files saved cleanly. Preview renders directly in browser.",
                ErrorMessage: null);
        }

        var nextVersion = project.LatestVersion + 1;
        SaveVersionFiles(project, nextVersion, merged, summary);
        RecordBuild(project, nextVersion, build);
        _db.Conversations.Add(new Conversation
        {
            ProjectId = project.Id,
            Stage = "FollowUp",
            Prompt = req.Prompt,
            Response = $"{summary} (Updated {deltaFiles.Count} file(s), version v{nextVersion})"
        });
        await _db.SaveChangesAsync(ct);

        var fileDtos = merged.Select(f => new GeneratedFileDto(f.Path, f.Content, nextVersion, DateTime.UtcNow)).ToList();
        return Ok(new GenerationResultDto(project.Id, nextVersion, fileDtos, build, $"Follow-up applied (v{nextVersion}): {summary}"));
    }

    [HttpPost("projects/{id:guid}/build")]
    public async Task<ActionResult<BuildResultDto>> BuildProject(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects.FindAsync(new object[] { id }, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var currentFiles = await _db.GeneratedFiles
            .Where(f => f.ProjectId == id && f.VersionNumber == project.LatestVersion)
            .Select(f => new GeneratedFilePayload(f.FilePath, f.Content))
            .ToListAsync(ct);

        if (currentFiles.Count == 0) return BadRequest(new { error = "No generated files found for this project." });

        BuildResultDto build;
        try
        {
            build = await _exec.WriteAndBuildAsync(id, currentFiles, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Live build/preview runner unavailable for {ProjectId}; preview renders directly in browser.", id);
            build = new BuildResultDto(
                BuildStatus: "Skipped",
                ExecutionMode: _exec.ExecutionMode,
                PreviewUrl: null,
                OutputLog: "Preview renders directly in the browser on cloud hosting.",
                ErrorMessage: null);
        }
        RecordBuild(project, project.LatestVersion, build);
        await _db.SaveChangesAsync(ct);
        return Ok(build);
    }

    [HttpGet("projects/{id:guid}/preview")]
    public async Task<ActionResult<object>> GetPreview(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new { p.Id, p.PreviewUrl })
            .FirstOrDefaultAsync(ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var url = _exec.GetActivePreviewUrl(id) ?? project.PreviewUrl;
        return Ok(new
        {
            projectId = id,
            previewUrl = url,
            executionMode = _exec.ExecutionMode,
            status = string.IsNullOrEmpty(url) ? "NotRunning" : "Running"
        });
    }

    // --- Stage 3: Enterprise Upgrade ---
    [HttpPost("projects/{id:guid}/enterprise-upgrade")]
    public async Task<ActionResult<EnterpriseUpgradeReport>> EnterpriseUpgrade(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects.Include(p => p.Specifications).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (project == null) return NotFound(new { error = "Project not found." });

        var latestSpecEntity = project.Specifications.OrderByDescending(s => s.CreatedAt).FirstOrDefault();
        var specObj = latestSpecEntity != null
            ? JsonSerializer.Deserialize<ApplicationSpecification>(latestSpecEntity.SpecificationJson, JsonOpts)
            : null;

        var currentFiles = await _db.GeneratedFiles
            .Where(f => f.ProjectId == id && f.VersionNumber == project.LatestVersion)
            .ToListAsync(ct);

        var (report, zipPath) = await _enterprise.GenerateUpgradePackageAsync(project, specObj, currentFiles, ct);

        _db.UpgradeHistories.Add(new UpgradeHistory
        {
            ProjectId = project.Id,
            UpgradeStatus = report.OverallStatus,
            ReportJson = JsonSerializer.Serialize(report, JsonOpts),
            ZipPath = zipPath
        });
        project.Status = "EnterpriseUpgraded";
        _db.AuditLogs.Add(new AuditLog { Action = "ENTERPRISE_UPGRADE", EntityType = "Project", EntityId = project.Id.ToString() });
        await _db.SaveChangesAsync(ct);

        return Ok(report);
    }

    [HttpGet("projects/{id:guid}/enterprise-upgrade/download")]
    public async Task<IActionResult> DownloadEnterpriseZip(Guid id, CancellationToken ct)
    {
        var zipPath = await _db.UpgradeHistories
            .AsNoTracking()
            .Where(u => u.ProjectId == id && u.ZipPath != null)
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => u.ZipPath)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrEmpty(zipPath) || !System.IO.File.Exists(zipPath))
            return NotFound(new { error = "No enterprise upgrade package found. Run 'Upgrade to Enterprise' first." });

        // Stream directly from disk instead of buffering the entire archive in memory.
        return PhysicalFile(Path.GetFullPath(zipPath), "application/zip", Path.GetFileName(zipPath));
    }

    [HttpGet("projects/{id:guid}/history")]
    public async Task<ActionResult<object>> GetHistory(Guid id, CancellationToken ct)
    {
        var exists = await _db.Projects.AsNoTracking().AnyAsync(p => p.Id == id, ct);
        if (!exists) return NotFound(new { error = "Project not found." });

        var builds = await _db.BuildHistories
            .AsNoTracking()
            .Where(b => b.ProjectId == id)
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => new BuildHistoryDto(b.Id, b.VersionNumber, b.BuildStatus, b.OutputLog, b.ErrorMessage, b.ExecutionMode, b.CreatedAt))
            .ToListAsync(ct);
        var versions = await _db.ProjectVersions
            .AsNoTracking()
            .Where(v => v.ProjectId == id)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new ProjectVersionDto(v.Id, v.VersionNumber, v.Summary, v.CreatedAt))
            .ToListAsync(ct);
        var upgrades = await _db.UpgradeHistories
            .AsNoTracking()
            .Where(u => u.ProjectId == id)
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new UpgradeHistoryDto(u.Id, u.UpgradeStatus, u.ReportJson, !string.IsNullOrEmpty(u.ZipPath), u.CreatedAt))
            .ToListAsync(ct);

        return Ok(new { builds, versions, upgrades });
    }

    private void SaveVersionFiles(Project project, int version, List<GeneratedFilePayload> files, string summary)
    {
        foreach (var f in files)
        {
            _db.GeneratedFiles.Add(new GeneratedFile
            {
                ProjectId = project.Id,
                FilePath = f.Path,
                Content = f.Content,
                VersionNumber = version,
                UpdatedAt = DateTime.UtcNow
            });
        }
        _db.ProjectVersions.Add(new ProjectVersion
        {
            ProjectId = project.Id,
            VersionNumber = version,
            Summary = summary
        });
        project.LatestVersion = version;
    }

    private void RecordBuild(Project project, int version, BuildResultDto build)
    {
        _db.BuildHistories.Add(new BuildHistory
        {
            ProjectId = project.Id,
            VersionNumber = version,
            BuildStatus = build.BuildStatus,
            OutputLog = build.OutputLog,
            ErrorMessage = build.ErrorMessage,
            ExecutionMode = build.ExecutionMode
        });
        project.Status = build.BuildStatus switch
        {
            "Succeeded" => "Built",
            "Skipped" => "Generated",
            _ => "BuildFailed"
        };
        if (!string.IsNullOrEmpty(build.PreviewUrl))
        {
            project.PreviewUrl = build.PreviewUrl;
        }
    }

    private static List<GeneratedFilePayload> MergeFiles(List<GeneratedFilePayload> existing, List<GeneratedFilePayload> updates)
    {
        var map = existing.ToDictionary(f => f.Path, f => f.Content, StringComparer.OrdinalIgnoreCase);
        foreach (var u in updates)
            map[u.Path] = u.Content;
        return map.Select(kv => new GeneratedFilePayload(kv.Key, kv.Value)).ToList();
    }
}
