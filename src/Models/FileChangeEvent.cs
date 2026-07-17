namespace Wingman.Models;

public enum ChangeType
{
    Created,
    Modified,
    Deleted
}

public class FileChangeEvent
{
    public required string FilePath { get; set; }
    public ChangeType Type { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public string? GitRoot { get; set; }
}
