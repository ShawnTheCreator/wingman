namespace Wingman.Models;

public class DiffHunk
{
    public int OldStartLine { get; set; }
    public int OldLineCount { get; set; }
    public int NewStartLine { get; set; }
    public int NewLineCount { get; set; }
    public List<string> Lines { get; set; } = new();
    public List<string> AddedLines { get; set; } = new();
    public List<string> RemovedLines { get; set; } = new();
}
