namespace Wingman.Models;

public class ContextPayload
{
    public string SessionId { get; set; } = Guid.NewGuid().ToString("N");
    public string Timestamp { get; set; } = DateTimeOffset.UtcNow.ToString("O");
    public string Language { get; set; } = "unknown";
    public string Framework { get; set; } = "unknown";
    public string TestFramework { get; set; } = "unknown";
    public required string ModifiedFile { get; set; }
    public string GitDiff { get; set; } = "";
    public List<string> AffectedSymbols { get; set; } = new();
    public List<string> DependencyContext { get; set; } = new();
    public List<string> ExistingTestPatterns { get; set; } = new();
    public ExecutionContext ExecutionContext { get; set; } = new();
}
