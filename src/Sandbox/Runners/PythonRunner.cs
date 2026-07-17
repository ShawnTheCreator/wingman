using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Wingman.Models;
using Wingman.Sandbox;

namespace Wingman.Sandbox.Runners;

public class PythonRunner
{
    private readonly ILogger _logger;

    public PythonRunner(ILogger logger)
    {
        _logger = logger;
    }

    public async Task<TestResult> RunAsync(TestSpecification spec, string workingDirectory, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var testFilePath = Path.Combine(workingDirectory, "test.py");
        await File.WriteAllTextAsync(testFilePath, spec.Code, cancellationToken);

        var psi = ProcessIsolation.CreateIsolatedStartInfo("python", $"-m pytest test.py -v", workingDirectory);
        
        using var process = new Process { StartInfo = psi };
        process.Start();
        
        ProcessIsolation.ApplyMemoryLimit(process, 512L * 1024 * 1024);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        await process.WaitForExitAsync(cancellationToken);
        stopwatch.Stop();

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        var passed = process.ExitCode == 0;

        return new TestResult
        {
            TestName = spec.Name,
            Passed = passed,
            ExecutionTime = stopwatch.Elapsed,
            ErrorMessage = passed ? null : stderr + "\n" + stdout,
            StackTrace = null
        };
    }
}
