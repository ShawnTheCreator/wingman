using System.Collections.Concurrent;
using Wingman.Models;

namespace Wingman.Services;

public enum PipelineStage
{
    Idle,
    Watching,
    Diffing,
    Assembling,
    ApiCall,
    Sandboxing,
    Result
}

public class TelemetrySession
{
    public string Time { get; set; } = "";
    public string File { get; set; } = "";
    public bool Passed { get; set; }
    public string Details { get; set; } = "";
}

public class TelemetryService
{
    public PipelineStage CurrentStage { get; set; } = PipelineStage.Idle;
    public string LastFileModified { get; set; } = string.Empty;
    public DateTimeOffset LastActivity { get; set; } = DateTimeOffset.UtcNow;
    public TimeSpan ApiDuration { get; set; }
    public TestResult? LastResult { get; set; }
    
    public ConcurrentQueue<TelemetrySession> History { get; } = new();

    public event Action? OnStateChanged;

    public void UpdateStage(PipelineStage stage, string file = "")
    {
        CurrentStage = stage;
        if (!string.IsNullOrEmpty(file))
        {
            LastFileModified = file;
            LastActivity = DateTimeOffset.UtcNow;
        }
        OnStateChanged?.Invoke();
    }

    public void AddHistory(TelemetrySession session)
    {
        History.Enqueue(session);
        while (History.Count > 20)
        {
            History.TryDequeue(out _);
        }
        OnStateChanged?.Invoke();
    }

    public void ForceRefresh()
    {
        OnStateChanged?.Invoke();
    }
}
