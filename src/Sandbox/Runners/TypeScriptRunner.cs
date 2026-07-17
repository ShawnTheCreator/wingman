using Microsoft.Extensions.Logging;
using Wingman.Models;

namespace Wingman.Sandbox.Runners;

public class TypeScriptRunner
{
    private readonly ILogger _logger;

    public TypeScriptRunner(ILogger logger)
    {
        _logger = logger;
    }

    public Task<TestResult> RunAsync(TestSpecification spec, string workingDirectory, CancellationToken cancellationToken)
    {
        _logger.LogWarning("TypeScript runner is not yet implemented");
        return Task.FromResult(new TestResult 
        { 
            TestName = spec.Name, 
            Passed = false, 
            ErrorMessage = "TypeScript runner is not yet implemented" 
        });
    }
}
