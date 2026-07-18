using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using LibGit2Sharp;
using Wingman.Models;

namespace Wingman.Services;

public class GitDiffExtractor : BackgroundService
{
    private readonly TelemetryService _telemetry;
    private readonly ILogger<GitDiffExtractor> _logger;
    private readonly ChannelReader<FileChangeEvent> _inputChannel;
    private readonly ChannelWriter<GitDiffResult> _outputChannel;

    public GitDiffExtractor(
        ILogger<GitDiffExtractor> logger,
        ChannelReader<FileChangeEvent> inputChannel,
        ChannelWriter<GitDiffResult> outputChannel,
        TelemetryService telemetry)
    {
        _telemetry = telemetry;
        _logger = logger;
        _inputChannel = inputChannel;
        _outputChannel = outputChannel;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var ev in _inputChannel.ReadAllAsync(stoppingToken))
        {
            try
            {
                var diffResult = ProcessEvent(ev);
                if (diffResult != null)
                {
                    _logger.LogInformation("Extracted diff for {path} ({hunks} hunks, symbols: {symbols})", 
                        diffResult.FilePath, diffResult.Hunks.Count, string.Join(", ", diffResult.AffectedSymbols));
                    await _outputChannel.WriteAsync(diffResult, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to extract diff for {path}", ev.FilePath);
            }
        }
    }

    private GitDiffResult? ProcessEvent(FileChangeEvent ev)
    {
        if (ev.Type == ChangeType.Deleted)
        {
            return new GitDiffResult
            {
                FilePath = ev.FilePath,
                IsDeleted = true
            };
        }

        if (string.IsNullOrEmpty(ev.GitRoot))
        {
            return ProcessUntrackedFile(ev.FilePath);
        }

        string? repoPath = null;
        try
        {
            repoPath = Repository.Discover(ev.GitRoot);
        }
        catch (Exception)
        {
            return ProcessUntrackedFile(ev.FilePath);
        }

        if (repoPath == null)
        {
            return ProcessUntrackedFile(ev.FilePath);
        }

        using var repo = new Repository(repoPath);
        
        var workDir = repo.Info.WorkingDirectory;
        var relativePath = Path.GetRelativePath(workDir, ev.FilePath).Replace('\\', '/');

        var status = repo.RetrieveStatus(relativePath);
        if (status == FileStatus.Unaltered)
        {
            return null;
        }

        if (status.HasFlag(FileStatus.NewInWorkdir) || status.HasFlag(FileStatus.NewInIndex))
        {
            return ProcessUntrackedFile(ev.FilePath);
        }

        var changes = repo.Diff.Compare<Patch>(new[] { relativePath });
        var patchEntry = changes.FirstOrDefault();

        if (patchEntry == null)
        {
             return null;
        }

        if (patchEntry.Patch != null && patchEntry.Patch.Contains("Binary files "))
        {
             _logger.LogWarning("Skipping binary file: {path}", ev.FilePath);
             return new GitDiffResult { FilePath = ev.FilePath, IsBinary = true };
        }

        var result = new GitDiffResult
        {
            FilePath = ev.FilePath,
            OldPath = patchEntry.OldPath != relativePath ? Path.Combine(workDir, patchEntry.OldPath) : null,
            IsDeleted = patchEntry.Status == ChangeKind.Deleted
        };

        var parserResult = ParsePatch(patchEntry.Patch);
        result.Hunks = parserResult;
        result.AffectedSymbols = ExtractAffectedSymbols(parserResult, ev.FilePath);

        return result;
    }

    private GitDiffResult ProcessUntrackedFile(string filePath)
    {
        if (!File.Exists(filePath))
            return null!;

        var lines = File.ReadAllLines(filePath);
        var hunk = new DiffHunk
        {
            OldStartLine = 0,
            OldLineCount = 0,
            NewStartLine = 1,
            NewLineCount = lines.Length,
            AddedLines = lines.ToList()
        };
        hunk.Lines.AddRange(lines.Select(l => "+" + l));

        var result = new GitDiffResult
        {
            FilePath = filePath,
            IsNewFile = true,
            Hunks = new List<DiffHunk> { hunk }
        };
        result.AffectedSymbols = ExtractAffectedSymbols(result.Hunks, filePath);
        
        return result;
    }

    private List<DiffHunk> ParsePatch(string patch)
    {
        var hunks = new List<DiffHunk>();
        var lines = patch.Split('\n');
        
        DiffHunk? currentHunk = null;

        foreach (var line in lines)
        {
            if (line.StartsWith("@@ "))
            {
                var match = Regex.Match(line, @"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@");
                if (match.Success)
                {
                    if (currentHunk != null) hunks.Add(currentHunk);
                    
                    currentHunk = new DiffHunk
                    {
                        OldStartLine = int.Parse(match.Groups[1].Value),
                        OldLineCount = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 1,
                        NewStartLine = int.Parse(match.Groups[3].Value),
                        NewLineCount = match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : 1
                    };
                }
            }
            else if (currentHunk != null)
            {
                if (line.StartsWith("+"))
                {
                    currentHunk.Lines.Add(line);
                    currentHunk.AddedLines.Add(line.Substring(1));
                }
                else if (line.StartsWith("-"))
                {
                    currentHunk.Lines.Add(line);
                    currentHunk.RemovedLines.Add(line.Substring(1));
                }
                else if (line.StartsWith(" ") || line == "")
                {
                    currentHunk.Lines.Add(line);
                }
            }
        }
        
        if (currentHunk != null)
            hunks.Add(currentHunk);

        return hunks;
    }

    private List<string> ExtractAffectedSymbols(List<DiffHunk> hunks, string filePath)
    {
        var symbols = new HashSet<string>();
        var ext = Path.GetExtension(filePath).ToLowerInvariant();

        Regex? regex = ext switch
        {
            ".cs" => new Regex(@"(?:public|private|protected|internal)\s+(?:[\w<>,\[\]]+\s+)+(\w+)\s*\(", RegexOptions.Compiled),
            ".py" => new Regex(@"def\s+(\w+)\s*\(", RegexOptions.Compiled),
            ".ts" or ".js" => new Regex(@"(?:function\s+(\w+)|(\w+)\s*=\s*function|(\w+)\s*\([^)]*\)\s*\{)", RegexOptions.Compiled),
            ".go" => new Regex(@"func\s+(?:\(\w+\s+\*?\w+\)\s+)?(\w+)\s*\(", RegexOptions.Compiled),
            _ => null
        };

        if (regex == null) return symbols.ToList();

        foreach (var hunk in hunks)
        {
            foreach (var line in hunk.AddedLines)
            {
                var match = regex.Match(line);
                if (match.Success)
                {
                    for (int i = 1; i <= match.Groups.Count - 1; i++)
                    {
                        if (match.Groups[i].Success)
                        {
                            symbols.Add(match.Groups[i].Value);
                            break;
                        }
                    }
                }
            }
        }

        return symbols.ToList();
    }
}
