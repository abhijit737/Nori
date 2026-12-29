using System.ComponentModel.DataAnnotations;

namespace Nori.Api.Application;

// --- Auth ---
public record RegisterRequest(
    [Required, MaxLength(120)] string Name,
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MinLength(6), MaxLength(100)] string Password);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record AuthResponse(string Token, Guid UserId, string Name, string Email, string Role);

// --- Projects ---
public record CreateProjectRequest(
    [Required, MaxLength(200)] string ProjectName,
    [MaxLength(2000)] string Description);

public record ProjectSummaryDto(
    Guid Id,
    string ProjectName,
    string Description,
    string Status,
    string? PreviewUrl,
    int LatestVersion,
    DateTime CreatedAt);

public record ProjectDetailDto(
    Guid Id,
    string ProjectName,
    string Description,
    string Status,
    string? PreviewUrl,
    int LatestVersion,
    DateTime CreatedAt,
    SpecificationDto? LatestSpecification,
    List<ConversationDto> Conversations,
    List<BuildHistoryDto> Builds,
    List<ProjectVersionDto> Versions,
    List<UpgradeHistoryDto> Upgrades);

// --- Stage 1: Requirements & Spec ---
public record AnalyzeRequirementRequest(
    [Required] Guid ProjectId,
    [Required, MinLength(5), MaxLength(4000)] string Prompt);

public record ClarificationQuestion(
    string Id,
    string Question,
    string Rationale,
    List<string> SuggestedOptions);

public record AnalyzeRequirementResponse(
    Guid ProjectId,
    string Summary,
    List<string> Ambiguities,
    List<ClarificationQuestion> Questions,
    string AiModel);

public record ClarifyAnswerItem(string QuestionId, string Question, string Answer);

public record ClarifyRequirementRequest(
    [Required] Guid ProjectId,
    [Required] List<ClarifyAnswerItem> Answers);

public record GenerateSpecificationRequest(
    [Required] Guid ProjectId,
    string? ExtraNotes);

public record EntitySpec(string Name, List<string> Properties);

public record ApplicationSpecification(
    string ApplicationName,
    string Description,
    List<string> Users,
    List<string> Screens,
    List<string> Features,
    List<EntitySpec> Entities,
    List<string> BusinessRules,
    List<string> ApiRequirements);

public record SpecificationDto(
    Guid Id,
    Guid ProjectId,
    string SpecificationJson,
    bool IsApproved,
    DateTime? ApprovedAt,
    DateTime CreatedAt);

public record UpdateSpecificationRequest([Required] string SpecificationJson);

// --- Stage 2: Code Generation, Files, Build, Preview, Follow-up ---
public record GeneratedFileDto(string FilePath, string Content, int VersionNumber, DateTime UpdatedAt);

public record GeneratedFilePayload(string Path, string Content);

public record GenerationResultDto(
    Guid ProjectId,
    int VersionNumber,
    List<GeneratedFileDto> Files,
    BuildResultDto Build,
    string Message);

public record FollowUpRequest(
    [Required, MinLength(3), MaxLength(3000)] string Prompt);

public record BuildResultDto(
    string BuildStatus,
    string ExecutionMode,
    string? PreviewUrl,
    string OutputLog,
    string? ErrorMessage);

public record BuildHistoryDto(
    Guid Id,
    int VersionNumber,
    string BuildStatus,
    string OutputLog,
    string? ErrorMessage,
    string ExecutionMode,
    DateTime CreatedAt);

public record ProjectVersionDto(Guid Id, int VersionNumber, string Summary, DateTime CreatedAt);

public record ConversationDto(Guid Id, string Stage, string Prompt, string Response, DateTime CreatedAt);

// --- Stage 3: Enterprise Upgrade ---
public record UpgradeHistoryDto(Guid Id, string UpgradeStatus, string ReportJson, bool HasZip, DateTime CreatedAt);

public record EnterpriseCheckItem(string Area, string Status, string Details, bool RequiresHumanReview);

public record EnterpriseUpgradeReport(
    string ProjectName,
    string UpgradedAtUtc,
    string OverallStatus,
    List<EnterpriseCheckItem> Items,
    List<string> SecurityFindings,
    List<string> NextSteps,
    string Disclaimer);

// --- System Status ---
public record SystemStatusDto(
    string AppName,
    bool AiConfigured,
    string AiProvider,
    string AiModel,
    string DatabaseProvider,
    bool DockerAvailable,
    string ExecutionMode);
