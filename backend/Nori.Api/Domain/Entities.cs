namespace Nori.Api.Domain;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Project> Projects { get; set; } = new List<Project>();
}

public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Draft"; // Draft, Clarifying, SpecReady, SpecApproved, Generating, Built, BuildFailed, EnterpriseUpgraded
    public string? PreviewUrl { get; set; }
    public int? PreviewPort { get; set; }
    public int LatestVersion { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Conversation> Conversations { get; set; } = new List<Conversation>();
    public ICollection<Specification> Specifications { get; set; } = new List<Specification>();
    public ICollection<GeneratedFile> GeneratedFiles { get; set; } = new List<GeneratedFile>();
    public ICollection<BuildHistory> BuildHistories { get; set; } = new List<BuildHistory>();
    public ICollection<ProjectVersion> ProjectVersions { get; set; } = new List<ProjectVersion>();
    public ICollection<UpgradeHistory> UpgradeHistories { get; set; } = new List<UpgradeHistory>();
}

public class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Stage { get; set; } = "Requirement"; // Requirement, Clarification, Specification, Generation, FollowUp, Enterprise
    public string Prompt { get; set; } = string.Empty;
    public string Response { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Specification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string SpecificationJson { get; set; } = "{}";
    public bool IsApproved { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class GeneratedFile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int VersionNumber { get; set; } = 1;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class BuildHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public int VersionNumber { get; set; }
    public string BuildStatus { get; set; } = "Pending"; // Pending, Succeeded, Failed
    public string OutputLog { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public string ExecutionMode { get; set; } = "LocalFallback"; // Docker, LocalFallback
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ProjectVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public int VersionNumber { get; set; }
    public string Summary { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class UpgradeHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string UpgradeStatus { get; set; } = "Completed";
    public string ReportJson { get; set; } = "{}";
    public string? ZipPath { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string MetadataJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
