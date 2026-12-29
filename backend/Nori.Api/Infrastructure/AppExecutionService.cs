using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Nori.Api.Application;

namespace Nori.Api.Infrastructure;

public interface IAppExecutionService
{
    bool DockerAvailable { get; }
    string ExecutionMode { get; }
    string GetProjectDirectory(Guid projectId);
    Task<BuildResultDto> WriteAndBuildAsync(Guid projectId, List<GeneratedFilePayload> files, CancellationToken ct = default);
    string? GetActivePreviewUrl(Guid projectId);
    void StopPreview(Guid projectId);
}

public class AppExecutionService : IAppExecutionService, IDisposable
{
    private readonly ILogger<AppExecutionService> _logger;
    private readonly string _workspaceRoot;
    private readonly string _templateDir;
    private readonly string _generatedRoot;
    private readonly ConcurrentDictionary<Guid, (Process Process, int Port)> _runningPreviews = new();
    private readonly bool _dockerAvailable;

    public bool DockerAvailable => _dockerAvailable;
    public string ExecutionMode => _dockerAvailable ? "Docker" : "LocalFallback";

    public AppExecutionService(IWebHostEnvironment env, ILogger<AppExecutionService> logger)
    {
        _logger = logger;
        // Resolve repo root from backend/Nori.Api
        _workspaceRoot = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", ".."));
        _templateDir = Path.Combine(_workspaceRoot, "templates", "react-vite-starter");
        _generatedRoot = Path.Combine(_workspaceRoot, "generated");
        Directory.CreateDirectory(_generatedRoot);
        _dockerAvailable = CheckDockerAvailable();
        _logger.LogInformation("Nori AppExecutionService initialized. Mode={Mode}, GeneratedRoot={Root}", ExecutionMode, _generatedRoot);
    }

    public string GetProjectDirectory(Guid projectId) =>
        Path.Combine(_generatedRoot, projectId.ToString("N"));

    public string? GetActivePreviewUrl(Guid projectId)
    {
        if (_runningPreviews.TryGetValue(projectId, out var entry) && !entry.Process.HasExited)
            return $"http://127.0.0.1:{entry.Port}";
        return null;
    }

    public void StopPreview(Guid projectId)
    {
        if (_runningPreviews.TryRemove(projectId, out var entry))
        {
            try
            {
                if (!entry.Process.HasExited)
                {
                    entry.Process.Kill(entireProcessTree: true);
                    entry.Process.WaitForExit(3000);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error stopping preview process for project {ProjectId}", projectId);
            }
            finally
            {
                entry.Process.Dispose();
            }
        }
    }

    public async Task<BuildResultDto> WriteAndBuildAsync(Guid projectId, List<GeneratedFilePayload> files, CancellationToken ct = default)
    {
        var projectDir = GetProjectDirectory(projectId);
        Directory.CreateDirectory(projectDir);

        // 1. Copy starter template config files if missing (never overwriting node_modules)
        CopyTemplateSkeleton(projectDir);

        // 2. Write validated generated files safely
        foreach (var file in files)
        {
            var target = PathSecurity.ResolveSafeChildPath(projectDir, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, file.Content, ct);
        }

        // 3. Ensure node_modules exists (reuse template cache via directory junction/symlink for fast builds)
        EnsureNodeModulesLinked(projectDir);

        // 4. Run Vite build in an isolated subprocess with timeout
        var viteBin = Path.Combine(projectDir, "node_modules", ".bin", OperatingSystem.IsWindows() ? "vite.cmd" : "vite");
        if (!File.Exists(viteBin))
        {
            var installResult = await RunProcessWithTimeoutAsync(
                OperatingSystem.IsWindows() ? "cmd.exe" : "npm",
                OperatingSystem.IsWindows() ? "/c npm install --no-audit --no-fund" : "install --no-audit --no-fund",
                projectDir,
                TimeSpan.FromSeconds(120),
                ct);

            if (installResult.ExitCode != 0)
                return new BuildResultDto("Failed", ExecutionMode, null, installResult.Output, $"npm install failed:\n{installResult.Error}");
        }

        var buildResult = await RunProcessWithTimeoutAsync(
            OperatingSystem.IsWindows() ? "cmd.exe" : viteBin,
            OperatingSystem.IsWindows() ? "/c npx vite build" : "build",
            projectDir,
            TimeSpan.FromSeconds(60),
            ct);

        if (buildResult.ExitCode != 0)
        {
            return new BuildResultDto(
                "Failed",
                ExecutionMode,
                GetActivePreviewUrl(projectId),
                buildResult.Output,
                string.IsNullOrWhiteSpace(buildResult.Error) ? buildResult.Output : buildResult.Error);
        }

        // 5. Restart isolated preview server on a free local port
        StopPreview(projectId);
        var port = FindFreePort();
        var previewProc = StartPreviewProcess(projectDir, port);
        _runningPreviews[projectId] = (previewProc, port);

        // Wait briefly for server to start listening
        await WaitForPortAsync(port, TimeSpan.FromSeconds(8), ct);

        var previewUrl = $"http://127.0.0.1:{port}";
        return new BuildResultDto("Succeeded", ExecutionMode, previewUrl, buildResult.Output, null);
    }

    private void CopyTemplateSkeleton(string projectDir)
    {
        if (!Directory.Exists(_templateDir)) return;

        string[] skeletonFiles = { "package.json", "vite.config.js", "tailwind.config.js", "postcss.config.js", "index.html", "src/main.jsx", "src/index.css" };
        foreach (var rel in skeletonFiles)
        {
            var src = Path.Combine(_templateDir, rel.Replace('/', Path.DirectorySeparatorChar));
            var dst = Path.Combine(projectDir, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(src) && !File.Exists(dst))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, overwrite: false);
            }
        }
    }

    private void EnsureNodeModulesLinked(string projectDir)
    {
        var templateModules = Path.Combine(_templateDir, "node_modules");
        var targetModules = Path.Combine(projectDir, "node_modules");
        if (Directory.Exists(targetModules) || !Directory.Exists(templateModules)) return;

        try
        {
            if (OperatingSystem.IsWindows())
            {
                var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{targetModules}\" \"{templateModules}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(5000);
            }
            else
            {
                Directory.CreateSymbolicLink(targetModules, templateModules);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not link cached node_modules into {Dir}", projectDir);
        }
    }

    private Process StartPreviewProcess(string projectDir, int port)
    {
        var psi = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "npx",
            Arguments = OperatingSystem.IsWindows()
                ? $"/c npx vite preview --host 127.0.0.1 --port {port} --strictPort"
                : $"vite preview --host 127.0.0.1 --port {port} --strictPort",
            WorkingDirectory = projectDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        proc.Start();
        return proc;
    }

    private static async Task WaitForPortAsync(int port, TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port, ct);
                return;
            }
            catch
            {
                await Task.Delay(250, ct);
            }
        }
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static bool CheckDockerAvailable()
    {
        try
        {
            var psi = new ProcessStartInfo("docker", "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit(3000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunProcessWithTimeoutAsync(
        string fileName,
        string args,
        string workingDir,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = args,
            WorkingDirectory = workingDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start process {fileName}");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);

        var outTask = proc.StandardOutput.ReadToEndAsync(cts.Token);
        var errTask = proc.StandardError.ReadToEndAsync(cts.Token);

        try
        {
            await proc.WaitForExitAsync(cts.Token);
            return (proc.ExitCode, await outTask, await errTask);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            return (-1, "", $"Process timed out after {timeout.TotalSeconds:0}s.");
        }
    }

    public void Dispose()
    {
        foreach (var projectId in _runningPreviews.Keys.ToList())
            StopPreview(projectId);
    }
}
