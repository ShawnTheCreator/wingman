namespace Wingman.Config;

public class WingmanConfig
{
    public WatchConfig Watch { get; set; } = new();
}

public class WatchConfig
{
    public List<string> Directories { get; set; } = new();
    public List<string> Extensions { get; set; } = new();
    public List<string> Exclude { get; set; } = new();
}
