using Microsoft.Extensions.Logging;
using Wingman.Models;

namespace Wingman.Sandbox.Runners;

public class GoRunner
{
    private readonly ILogger _logger;

    public GoRunner(ILogger logger)
    {
        _logger = logger;
    }

    public Task<TestResult> RunAsync(TestSpecification spec, string workingDirectory, CancellationToken cancellationToken)
    {
        _logger.LogWarning("Go runner is not yet implemented");
        return Task.FromResult(new TestResult 
        { 
            TestName = spec.Name, 
            Passed = false, 
            ErrorMessage = "Go runner is not yet implemented" 
        });
    }
}
