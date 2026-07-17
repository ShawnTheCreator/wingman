namespace Wingman.Models;

public class TestSpecification
{
    public required string Name { get; set; }
    public required string Code { get; set; }
    public required string Language { get; set; }
}

public class OpenAiResponse
{
    public List<TestSpecification>? Tests { get; set; }
}
