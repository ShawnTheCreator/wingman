using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Threading.Channels;
using LibGit2Sharp;
using Wingman.Config;
using Wingman.Models;

namespace Wingman.Services;

public class FileWatcherService : BackgroundService
{
    private readonly TelemetryService _telemetry;
    private readonly ILogger<FileWatcherService> _logger;
    private readonly WingmanConfig _config;
    private readonly ChannelWriter<FileChangeEvent> _channelWriter;
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _lastEventTimes = new();
    private readonly TimeSpan _debounceThreshold = TimeSpan.FromMilliseconds(500);

    public FileWatcherService(
        ILogger<FileWatcherService> logger,
        IOptions<WingmanConfig> config,
        ChannelWriter<FileChangeEvent> channelWriter,
        TelemetryService telemetry)
    {
        _telemetry = telemetry;
        _logger = logger;
        _config = config.Value;
        _channelWriter = channelWriter;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var directories = _config.Watch?.Directories ?? new List<string>();
        if (!directories.Any())
        {
            _logger.LogWarning("No watch directories configured.");
            return;
        }

        foreach (var dir in directories)
        {
            if (!Directory.Exists(dir))
            {
                _logger.LogWarning("Directory does not exist: {dir}", dir);
                continue;
            }

            var watcher = new FileSystemWatcher(dir)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
                IncludeSubdirectories = true,
                EnableRaisingEvents = true
            };

            watcher.Created += (s, e) => OnFileEvent(e.FullPath, ChangeType.Created);
            watcher.Changed += (s, e) => OnFileEvent(e.FullPath, ChangeType.Modified);
            watcher.Deleted += (s, e) => OnFileEvent(e.FullPath, ChangeType.Deleted);

            _watchers.Add(watcher);
            _logger.LogInformation("Watching directory: {dir}", dir);
        }

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private void OnFileEvent(string fullPath, ChangeType changeType)
    {
        // 1. Filter extensions
        var ext = Path.GetExtension(fullPath);
        var allowedExts = _config.Watch?.Extensions ?? new List<string>();
        if (allowedExts.Any() && !allowedExts.Contains(ext, StringComparer.OrdinalIgnoreCase))
            return;

        // 2. Filter directories
        var normalizedPath = fullPath.Replace('\\', '/');
        if (normalizedPath.Contains("/bin/") || normalizedPath.Contains("/obj/") || 
            normalizedPath.Contains("/node_modules/") || normalizedPath.Contains("/.git/") ||
            normalizedPath.Contains("/.wingman/"))
            return;

        // 3. Debounce
        var now = DateTimeOffset.UtcNow;
        if (_lastEventTimes.TryGetValue(fullPath, out var lastTime))
        {
            if ((now - lastTime) < _debounceThreshold)
                return;
        }
        _lastEventTimes[fullPath] = now;

        // 4. Git root and .gitignore check
        string? gitRoot = FindGitRoot(fullPath);
        if (gitRoot != null)
        {
            try
            {
                using var repo = new Repository(gitRoot);
                if (repo.Ignore.IsPathIgnored(fullPath))
                    return;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to check git ignore for {path}", fullPath);
            }
        }

        var ev = new FileChangeEvent
        {
            FilePath = fullPath,
            Type = changeType,
            Timestamp = now,
            GitRoot = gitRoot
        };

        if (_channelWriter.TryWrite(ev))
        {
            _telemetry.UpdateStage(PipelineStage.Diffing, fullPath);
            _logger.LogInformation("Event: {type} {path}", changeType, fullPath);
        }
    }

    private string? FindGitRoot(string path)
    {
        var currentDir = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(currentDir))
        {
            if (Directory.Exists(Path.Combine(currentDir, ".git")))
            {
                return currentDir;
            }
            currentDir = Path.GetDirectoryName(currentDir);
        }
        return null;
    }

    public override void Dispose()
    {
        foreach (var watcher in _watchers)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
        }
        _watchers.Clear();
        base.Dispose();
    }
}
