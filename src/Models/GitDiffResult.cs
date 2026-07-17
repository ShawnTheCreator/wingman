namespace Wingman.Models;

public class GitDiffResult
{
    public required string FilePath { get; set; }
    public string? OldPath { get; set; }
    public bool IsNewFile { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsBinary { get; set; }
    public List<DiffHunk> Hunks { get; set; } = new();
    public List<string> AffectedSymbols { get; set; } = new();
}
