namespace Nori.Api.Infrastructure;

public static class PathSecurity
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".js", ".jsx", ".ts", ".tsx", ".css", ".html", ".json", ".svg", ".md", ".yml", ".yaml", ".cs", ".csproj", ".env.example"
    };

    private static readonly string[] BlockedSegments =
    {
        "..", "node_modules", ".git", "bin", "obj"
    };

    public static bool TryNormalizeRelativePath(string rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath)) return false;

        var cleaned = rawPath.Replace('\\', '/').Trim().TrimStart('/');
        if (cleaned.Contains(':') || cleaned.StartsWith('/')) return false;

        var segments = cleaned.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;

        foreach (var seg in segments)
        {
            if (BlockedSegments.Contains(seg, StringComparer.OrdinalIgnoreCase)) return false;
            if (seg.Any(c => c == '\0' || c == '<' || c == '>' || c == '|' || c == '*' || c == '?')) return false;
        }

        var joined = string.Join('/', segments);
        var fileName = segments[^1];
        if (!fileName.Equals("Dockerfile", StringComparison.OrdinalIgnoreCase) &&
            !fileName.Equals(".gitignore", StringComparison.OrdinalIgnoreCase) &&
            !fileName.Equals(".env.example", StringComparison.OrdinalIgnoreCase))
        {
            var ext = Path.GetExtension(fileName);
            if (!AllowedExtensions.Contains(ext)) return false;
        }

        normalized = joined;
        return true;
    }

    public static string ResolveSafeChildPath(string rootDir, string relativePath)
    {
        if (!TryNormalizeRelativePath(relativePath, out var normalized))
            throw new InvalidOperationException($"Unsafe file path rejected: {relativePath}");

        var fullRoot = Path.GetFullPath(rootDir);
        var fullTarget = Path.GetFullPath(Path.Combine(fullRoot, normalized.Replace('/', Path.DirectorySeparatorChar)));

        if (!fullTarget.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Path traversal blocked: {relativePath}");

        return fullTarget;
    }
}
