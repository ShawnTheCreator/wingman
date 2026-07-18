using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Wingman.Models;

namespace Wingman.Services;

public class ContextAssembler : BackgroundService
{
    private readonly TelemetryService _telemetry;
    private readonly ILogger<ContextAssembler> _logger;
    private readonly ChannelReader<GitDiffResult> _inputChannel;
    private readonly ChannelWriter<ContextPayload> _outputChannel;

    public ContextAssembler(
        ILogger<ContextAssembler> logger,
        ChannelReader<GitDiffResult> inputChannel,
        ChannelWriter<ContextPayload> outputChannel,
        TelemetryService telemetry)
    {
        _telemetry = telemetry;
        _logger = logger;
        _inputChannel = inputChannel;
        _outputChannel = outputChannel;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var diff in _inputChannel.ReadAllAsync(stoppingToken))
        {
            try
            {
                _telemetry.UpdateStage(PipelineStage.ApiCall, diff.FilePath);
                var payload = AssembleContext(diff);
                if (payload != null)
                {
                    var json = JsonSerializer.Serialize(payload, WingmanJsonContext.Default.ContextPayload);
                    _logger.LogInformation("Context Payload Generated: {path} (Size: {size} bytes, Est. Tokens: {tokens})", 
                        Path.GetFileName(payload.ModifiedFile), json.Length, json.Length / 4);
                    _logger.LogDebug("Payload JSON:\n{json}", json);
                    await _outputChannel.WriteAsync(payload, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to assemble context for {path}", diff.FilePath);
            }
        }
    }

    private ContextPayload? AssembleContext(GitDiffResult diff)
    {
        if (diff.IsDeleted || diff.IsBinary)
            return null;

        var payload = new ContextPayload
        {
            ModifiedFile = diff.FilePath,
            AffectedSymbols = diff.AffectedSymbols
        };

        DetectLanguageAndFrameworks(diff.FilePath, payload);
        
        payload.GitDiff = FormatGitDiff(diff.Hunks);
        payload.DependencyContext = FindDependencyContext(diff.FilePath);
        payload.ExistingTestPatterns = FindExistingTestPatterns(diff.FilePath);
        
        EnforceBudget(payload);

        return payload;
    }

    private void DetectLanguageAndFrameworks(string filePath, ContextPayload payload)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        switch (ext)
        {
            case ".cs":
                payload.Language = "csharp";
                payload.TestFramework = "xunit"; 
                break;
            case ".py":
                payload.Language = "python";
                payload.TestFramework = "pytest";
                break;
            case ".ts":
            case ".js":
                payload.Language = ext == ".ts" ? "typescript" : "javascript";
                payload.TestFramework = "jest";
                break;
            case ".go":
                payload.Language = "go";
                payload.TestFramework = "go test";
                break;
            default:
                payload.Language = "unknown";
                payload.TestFramework = "unknown";
                break;
        }
        
        payload.ExecutionContext.TestFramework = payload.TestFramework;
    }

    private string FormatGitDiff(List<DiffHunk> hunks)
    {
        var lines = new List<string>();
        foreach (var hunk in hunks)
        {
            lines.Add($"@@ -{hunk.OldStartLine},{hunk.OldLineCount} +{hunk.NewStartLine},{hunk.NewLineCount} @@");
            lines.AddRange(hunk.Lines.Select(l => l.TrimEnd()));
        }
        
        if (lines.Count > 100)
        {
            lines = lines.Take(100).ToList();
            lines.Add("... (diff truncated)");
        }
        
        return string.Join("\n", lines);
    }

    private List<string> FindDependencyContext(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return new List<string>();

        var siblings = Directory.GetFiles(dir)
            .Where(f => f != filePath && Path.GetExtension(f) == Path.GetExtension(filePath))
            .Take(2)
            .ToList();

        var contextList = new List<string>();
        foreach (var sib in siblings)
        {
            var lines = File.ReadLines(sib).Take(50).ToList();
            contextList.Add($"// File: {Path.GetFileName(sib)}\n" + string.Join("\n", lines));
        }

        return contextList;
    }

    private List<string> FindExistingTestPatterns(string filePath)
    {
        var rootDir = Path.GetDirectoryName(filePath);
        while (!string.IsNullOrEmpty(rootDir))
        {
            var testDirs = new[] { "tests", "test", "spec", "__tests__" };
            foreach (var td in testDirs)
            {
                var testDirPath = Path.Combine(rootDir, td);
                if (Directory.Exists(testDirPath))
                {
                    var testFile = Directory.GetFiles(testDirPath, "*.*", SearchOption.AllDirectories)
                        .FirstOrDefault(f => Path.GetExtension(f) == Path.GetExtension(filePath));
                    
                    if (testFile != null)
                    {
                        var lines = File.ReadLines(testFile).Take(30).ToList();
                        return new List<string> { $"// Test Pattern: {Path.GetFileName(testFile)}\n" + string.Join("\n", lines) };
                    }
                }
            }
            rootDir = Path.GetDirectoryName(rootDir);
        }
        return new List<string>();
    }

    private void EnforceBudget(ContextPayload payload)
    {
        const int TargetTokens = 1024;
        const int TokenToChars = 4;
        int maxChars = TargetTokens * TokenToChars;

        var json = JsonSerializer.Serialize(payload, WingmanJsonContext.Default.ContextPayload);
        if (json.Length <= maxChars + (maxChars * 0.1))
            return;

        if (payload.DependencyContext.Any())
        {
            payload.DependencyContext.Clear();
            json = JsonSerializer.Serialize(payload, WingmanJsonContext.Default.ContextPayload);
            if (json.Length <= maxChars + (maxChars * 0.1)) return;
        }

        if (payload.ExistingTestPatterns.Any())
        {
            payload.ExistingTestPatterns.Clear();
            json = JsonSerializer.Serialize(payload, WingmanJsonContext.Default.ContextPayload);
            if (json.Length <= maxChars + (maxChars * 0.1)) return;
        }

        if (payload.GitDiff.Length > 500)
        {
            payload.GitDiff = payload.GitDiff.Substring(0, 500) + "... (truncated for budget)";
        }
    }
}
