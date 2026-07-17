namespace Wingman.Models;

public class ExecutionContext
{
    public string LastKnownState { get; set; } = "unknown";
    public List<string> FailingTests { get; set; } = new();
    public string TestFramework { get; set; } = "unknown";
}
