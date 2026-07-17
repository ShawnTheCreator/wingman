namespace Wingman.Models;

public class TestResult
{
    public required string TestName { get; set; }
    public bool Passed { get; set; }
    public TimeSpan ExecutionTime { get; set; }
    public string? ErrorMessage { get; set; }
    public string? StackTrace { get; set; }
    public int? CoveragePercent { get; set; }
}
