using System.Text;
using System.Text.Json;
using Nori.Api.Application;

namespace Nori.Api.Infrastructure;

public class AiNotConfiguredException : Exception
{
    public AiNotConfiguredException()
        : base("AI API key is not configured. Set GROQ_API_KEY or GEMINI_API_KEY in your environment variables.") { }
}

public interface IAiService
{
    bool IsConfigured { get; }
    string Provider { get; }
    string Model { get; }
    Task<AnalyzeRequirementResponse> AnalyzeRequirementAsync(Guid projectId, string prompt, CancellationToken ct = default);
    Task<ApplicationSpecification> GenerateSpecificationAsync(string projectName, string conversationTranscript, string? extraNotes, CancellationToken ct = default);
    Task<List<GeneratedFilePayload>> GenerateAppFilesAsync(ApplicationSpecification spec, CancellationToken ct = default);
    Task<(List<GeneratedFilePayload> UpdatedFiles, string Summary)> ApplyFollowUpAsync(ApplicationSpecification spec, List<GeneratedFilePayload> existingFiles, string followUpPrompt, CancellationToken ct = default);
    Task<List<GeneratedFilePayload>> RepairBuildAsync(ApplicationSpecification spec, List<GeneratedFilePayload> existingFiles, string buildError, CancellationToken ct = default);
}

public class AiService : IAiService
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<AiService> _logger;
    private readonly string _generationRules;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public AiService(HttpClient http, IConfiguration config, ILogger<AiService> logger, IWebHostEnvironment env)
    {
        _http = http;
        _config = config;
        _logger = logger;
        var rulesPath = Path.Combine(env.ContentRootPath, "Infrastructure", "GenerationRules.md");
        _generationRules = File.Exists(rulesPath) ? File.ReadAllText(rulesPath) : string.Empty;
    }

    private string? GroqApiKey =>
        Environment.GetEnvironmentVariable("GROQ_API_KEY")
        ?? _config["Groq:ApiKey"];

    private string? GeminiApiKey =>
        Environment.GetEnvironmentVariable("GEMINI_API_KEY")
        ?? _config["Gemini:ApiKey"];

    private bool UseGroq =>
        !string.IsNullOrWhiteSpace(GroqApiKey) ||
        (GeminiApiKey?.StartsWith("gsk_", StringComparison.Ordinal) ?? false);

    private string? ActiveApiKey => UseGroq ? (GroqApiKey ?? GeminiApiKey) : GeminiApiKey;

    public string Provider => UseGroq ? "Groq" : "Google Gemini";

    public string Model => UseGroq
        ? (Environment.GetEnvironmentVariable("GROQ_MODEL") ?? _config["Groq:Model"] ?? "openai/gpt-oss-120b")
        : (Environment.GetEnvironmentVariable("GEMINI_MODEL") ?? _config["Gemini:Model"] ?? "gemini-3.5-flash-lite");

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ActiveApiKey);

    private async Task<string> GenerateJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new AiNotConfiguredException();

        if (UseGroq)
            return await GenerateGroqJsonAsync(systemPrompt, userPrompt, ct);

        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent";

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[] { new { text = systemPrompt } }
            },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = userPrompt } }
                }
            },
            generationConfig = new
            {
                temperature = 0.25,
                responseMimeType = "application/json"
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-goog-api-key", ActiveApiKey!);

        using var res = await _http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);

        if (!res.IsSuccessStatusCode)
        {
            var detail = ExtractErrorMessage(body);
            _logger.LogError("Gemini API failed ({StatusCode}): {Detail}", (int)res.StatusCode, detail);
            if ((int)res.StatusCode == 503 || detail.Contains("high demand", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Experienced high demand. Try again.");
            throw new InvalidOperationException($"Gemini API request failed with status {(int)res.StatusCode} for model '{Model}': {detail}");
        }

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString();

        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Gemini returned an empty response.");

        return StripMarkdownCodeFences(text);
    }

    private async Task<string> GenerateGroqJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct)
    {
        const string url = "https://api.groq.com/openai/v1/chat/completions";

        // Attempt 1 with strict json_object mode; if Groq fails JSON validation, retry once without response_format
        // and extract the JSON object from the returned text.
        foreach (var useJsonMode in new[] { true, false })
        {
            object payload = useJsonMode
                ? new
                {
                    model = Model,
                    temperature = 0.15,
                    max_completion_tokens = 16384,
                    response_format = new { type = "json_object" },
                    messages = new object[]
                    {
                        new { role = "system", content = systemPrompt + "\nRespond with valid raw JSON only. Escape all quotes and newlines inside string values properly. No markdown or extra commentary." },
                        new { role = "user", content = userPrompt }
                    }
                }
                : new
                {
                    model = Model,
                    temperature = 0.15,
                    max_completion_tokens = 16384,
                    messages = new object[]
                    {
                        new { role = "system", content = systemPrompt + "\nRespond with valid raw JSON only. Escape all quotes and newlines inside string values properly. No markdown or extra commentary." },
                        new { role = "user", content = userPrompt }
                    }
                };

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("Authorization", $"Bearer {ActiveApiKey!}");

            using var res = await _http.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);

            if (!res.IsSuccessStatusCode)
            {
                var detail = ExtractErrorMessage(body);
                _logger.LogError("Groq API failed ({StatusCode}, jsonMode={JsonMode}): {Detail}", (int)res.StatusCode, useJsonMode, detail);

                if (useJsonMode && (int)res.StatusCode == 400 &&
                    (detail.Contains("Failed to generate JSON", StringComparison.OrdinalIgnoreCase) ||
                     detail.Contains("json_validate_failed", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if ((int)res.StatusCode == 429 || (int)res.StatusCode == 503 ||
                    detail.Contains("high demand", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Experienced high demand. Try again.");

                throw new InvalidOperationException("Faced problem, try again.");
            }

            using var doc = JsonDocument.Parse(body);
            var text = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("Faced problem, try again.");

            var extracted = ExtractFirstJsonObject(StripMarkdownCodeFences(text));
            if (extracted != null) return extracted;
        }

        throw new InvalidOperationException("Faced problem, try again.");
    }

    private static string? ExtractFirstJsonObject(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && end > start)
            return text[start..(end + 1)];
        return null;
    }

    private static string ExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) &&
                err.TryGetProperty("message", out var msg))
            {
                return msg.GetString() ?? "Unknown Gemini error.";
            }
        }
        catch
        {
            // ignore non-JSON body
        }
        return body.Length > 250 ? body[..250] : body;
    }

    private static string StripMarkdownCodeFences(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.StartsWith("```"))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine > 0) trimmed = trimmed[(firstNewLine + 1)..];
            if (trimmed.EndsWith("```")) trimmed = trimmed[..^3];
        }
        return trimmed.Trim();
    }

    public async Task<AnalyzeRequirementResponse> AnalyzeRequirementAsync(Guid projectId, string prompt, CancellationToken ct = default)
    {
        const string sys = """
            You are Nori, a helpful product analyst understanding a non-technical user's application idea.
            First understand what the user wants to achieve, identify missing or ambiguous BUSINESS requirements, and ask 3 to 5 crisp, plain-English clarification questions.

            STRICT RULES:
            - Ask ONLY business, workflow, and product questions (e.g., who uses it, what actions each role can perform, key information to track, approval rules, booking/cancellation rules, notifications, search/filtering needs, reports).
            - NEVER ask technical questions. Do NOT ask about: authentication methods (OAuth/JWT/SSO), tech stack, frameworks, programming languages, databases, cloud/hosting, APIs, or architecture.
            - Use simple, everyday language a business owner can answer easily.

            Return ONLY valid JSON matching this schema:
            {
              "summary": "string",
              "ambiguities": ["string"],
              "questions": [
                {
                  "id": "q1",
                  "question": "string",
                  "rationale": "string",
                  "suggestedOptions": ["string"]
                }
              ]
            }
            """;

        var json = await GenerateJsonAsync(sys, $"User requirement:\n{prompt}", ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var summary = root.TryGetProperty("summary", out var s) ? s.GetString() ?? "" : "";
        var ambiguities = root.TryGetProperty("ambiguities", out var a)
            ? JsonSerializer.Deserialize<List<string>>(a.GetRawText(), JsonOpts) ?? new()
            : new();
        var questions = root.TryGetProperty("questions", out var q)
            ? JsonSerializer.Deserialize<List<ClarificationQuestion>>(q.GetRawText(), JsonOpts) ?? new()
            : new();

        return new AnalyzeRequirementResponse(projectId, summary, ambiguities, questions, Model);
    }

    public async Task<ApplicationSpecification> GenerateSpecificationAsync(string projectName, string conversationTranscript, string? extraNotes, CancellationToken ct = default)
    {
        const string sys = """
            You are Nori, a senior product analyst.
            Generate a clean, structured application specification from the requirement and clarification answers.

            SECURITY & ROLE RULES (ALWAYS APPLY):
            - Always include "SuperAdmin" in "users" with FULL access to every feature, record, setting, and user management action in the system.
            - Include additional domain-appropriate user roles based on the prompt (e.g., Admin, Manager, Staff, Doctor, Receptionist, Patient, Customer, etc.).
            - In "businessRules", ALWAYS explicitly state:
              1. Who has authority to delete users (default: ONLY SuperAdmin, unless the user's prompt explicitly grants user-deletion authority to another role).
              2. Each role's exact permissions, adapting dynamically to every rule requested in the user's prompt.
            - Do NOT include technical jargon like "Role-based access control (RBAC)" or "JWT" inside "features" — describe concrete user-facing business capabilities instead.

            Return ONLY valid JSON matching this exact schema:
            {
              "applicationName": "string",
              "description": "string",
              "users": ["string"],
              "screens": ["string"],
              "features": ["string"],
              "entities": [{ "name": "string", "properties": ["string"] }],
              "businessRules": ["string"],
              "apiRequirements": ["string"]
            }
            """;

        var user = $"Project Name: {projectName}\n\nConversation:\n{conversationTranscript}\n\nExtra notes:\n{extraNotes ?? "None"}";
        var json = await GenerateJsonAsync(sys, user, ct);
        var spec = JsonSerializer.Deserialize<ApplicationSpecification>(json, JsonOpts)
                   ?? throw new InvalidOperationException("Could not parse application specification JSON from Gemini.");
        return spec;
    }

    public async Task<List<GeneratedFilePayload>> GenerateAppFilesAsync(ApplicationSpecification spec, CancellationToken ct = default)
    {
        const string sys = """
            You are Nori, a senior React + Vite + Tailwind CSS developer.
            Generate a complete, polished, IMMEDIATELY RUNNABLE React application (JSX, no TypeScript errors) using ONLY these pre-installed packages:
            - react, react-dom
            - lucide-react (icons)
            - tailwindcss (utility classes)

            Rules:
            - Keep output concise and focused: generate 3 to 5 clean, well-structured files (e.g., index.html, src/App.jsx, src/components/..., src/pages/...).
            - EVERY primary entity MUST have FULL working CRUD operations (Add new record via form/modal, View list/table, Edit existing record, Delete record, plus Search/Filter) with React state persisted to localStorage and 3-5 realistic seed rows.
            - Wire ALL sidebar/tab navigation buttons to actually switch views and work interactively — no dead buttons or placeholder screens.
            - Use localStorage safely (try/catch) so it works everywhere.
            - Ensure src/App.jsx imports everything cleanly with exact relative paths and default-exports App.
            - Do NOT generate package.json, vite.config.js, postcss.config.js, or tailwind.config.js (the starter template already provides them).
            - Do NOT use external image URLs that might fail to load.
            - Avoid long comments or unnecessary boilerplate so the JSON response completes cleanly.
            - Make the UI modern, responsive, dark-slate themed, crisp, and professional.
            - Return ONLY valid JSON:
              {
                "files": [
                  { "path": "index.html", "content": "..." },
                  { "path": "src/App.jsx", "content": "..." },
                  { "path": "src/components/...", "content": "..." },
                  { "path": "src/pages/...", "content": "..." }
                ]
              }
            """;

        var specJson = JsonSerializer.Serialize(spec, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var fullSys = string.IsNullOrWhiteSpace(_generationRules) ? sys : $"{sys}\n\n{_generationRules}";
        var json = await GenerateJsonAsync(fullSys, $"Approved specification:\n{specJson}", ct);
        return ParseFilesEnvelope(json);
    }

    public async Task<(List<GeneratedFilePayload> UpdatedFiles, string Summary)> ApplyFollowUpAsync(
        ApplicationSpecification spec,
        List<GeneratedFilePayload> existingFiles,
        string followUpPrompt,
        CancellationToken ct = default)
    {
        const string sys = """
            You are Nori, modifying an existing working React + Vite + Tailwind CSS application.
            Return ONLY the files that need to be added or updated — do NOT unnecessarily regenerate unchanged files.
            Preserve all existing working features.
            Use ONLY react, react-dom, lucide-react, and tailwindcss.
            Return ONLY valid JSON:
            {
              "summary": "Short description of the changes made",
              "files": [
                { "path": "src/...", "content": "FULL updated file content" }
              ]
            }
            """;

        var context = BuildFilesContext(existingFiles);
        var user = $"Spec: {JsonSerializer.Serialize(spec, JsonOpts)}\n\nExisting files:\n{context}\n\nRequested change:\n{followUpPrompt}";
        var fullSys = string.IsNullOrWhiteSpace(_generationRules) ? sys : $"{sys}\n\nPreserve and enforce these rules unless the user explicitly asks to change one:\n{_generationRules}";
        var json = await GenerateJsonAsync(fullSys, user, ct);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var summary = root.TryGetProperty("summary", out var s) ? s.GetString() ?? "Applied follow-up changes" : "Applied follow-up changes";
        var files = ParseFilesEnvelope(json);
        return (files, summary);
    }

    public async Task<List<GeneratedFilePayload>> RepairBuildAsync(
        ApplicationSpecification spec,
        List<GeneratedFilePayload> existingFiles,
        string buildError,
        CancellationToken ct = default)
    {
        const string sys = """
            You are Nori, repairing a Vite React build error.
            Analyze the error and return ONLY the fixed file(s) with complete valid content.
            Return ONLY valid JSON:
            {
              "files": [
                { "path": "src/...", "content": "FULL fixed file content" }
              ]
            }
            """;

        var context = BuildFilesContext(existingFiles);
        var user = $"Build error:\n{buildError}\n\nExisting files:\n{context}";
        var json = await GenerateJsonAsync(sys, user, ct);
        return ParseFilesEnvelope(json);
    }

    private static string UnescapeIfDoubleEncoded(string content)
    {
        var s = content;
        if (s.Contains("\\n", StringComparison.Ordinal) && !s.Contains('\n'))
        {
            s = s
                .Replace("\\\\", "\0")
                .Replace("\\r\\n", "\n")
                .Replace("\\n", "\n")
                .Replace("\\t", "\t")
                .Replace("\\\"", "\"")
                .Replace("\\'", "'")
                .Replace("\0", "\\");
        }
        return s.Replace("\\`", "`").Replace("\\${", "${");
    }

    private static List<GeneratedFilePayload> ParseFilesEnvelope(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Handle double-encoded JSON strings returned occasionally by LLMs.
        if (root.ValueKind == JsonValueKind.String)
        {
            var inner = root.GetString();
            if (string.IsNullOrWhiteSpace(inner))
                throw new InvalidOperationException("Faced problem, try again.");
            return ParseFilesEnvelope(inner);
        }

        var list = new List<GeneratedFilePayload>();

        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("files", out var filesEl))
        {
            if (filesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in filesEl.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object) continue;
                    var path = el.TryGetProperty("path", out var pEl) ? pEl.GetString() ?? "" : "";
                    var content = el.TryGetProperty("content", out var cEl) ? cEl.GetString() ?? "" : "";
                    if (!PathSecurity.TryNormalizeRelativePath(path, out var safePath))
                        continue;
                    list.Add(new GeneratedFilePayload(safePath, UnescapeIfDoubleEncoded(content)));
                }
            }
            else if (filesEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in filesEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.String) continue;
                    if (!PathSecurity.TryNormalizeRelativePath(prop.Name, out var safePath))
                        continue;
                    list.Add(new GeneratedFilePayload(safePath, prop.Value.GetString() ?? ""));
                }
            }
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            // Fallback: { "src/App.jsx": "..." } dictionary format.
            foreach (var prop in root.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String) continue;
                if (!PathSecurity.TryNormalizeRelativePath(prop.Name, out var safePath))
                    continue;
                list.Add(new GeneratedFilePayload(safePath, prop.Value.GetString() ?? ""));
            }
        }

        if (list.Count == 0)
            throw new InvalidOperationException("Faced problem, try again.");

        return list;
    }

    private static string BuildFilesContext(List<GeneratedFilePayload> files)
    {
        var sb = new StringBuilder();
        foreach (var f in files.OrderBy(x => x.Path))
        {
            sb.AppendLine($"--- FILE: {f.Path} ---");
            sb.AppendLine(f.Content);
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
