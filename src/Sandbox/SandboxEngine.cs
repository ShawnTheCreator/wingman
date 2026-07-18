using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Wingman.Models;
using Wingman.Sandbox.Runners;
using Wingman.Services;

namespace Wingman.Sandbox;

public class SandboxEngine : BackgroundService
{
    private readonly ILogger<SandboxEngine> _logger;
    private readonly ChannelReader<List<TestSpecification>> _inputChannel;
    private readonly ChannelWriter<List<TestResult>> _outputChannel;
    private readonly Wingman.Services.TelemetryService _telemetry;

    public SandboxEngine(
        ILogger<SandboxEngine> logger,
        ChannelReader<List<TestSpecification>> inputChannel,
        ChannelWriter<List<TestResult>> outputChannel,
        Wingman.Services.TelemetryService telemetry)
    {
        _logger = logger;
        _inputChannel = inputChannel;
        _outputChannel = outputChannel;
        _telemetry = telemetry;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var specs in _inputChannel.ReadAllAsync(stoppingToken))
        {
            var results = new List<TestResult>();
            foreach (var spec in specs)
            {
                try
                {
                    var result = await ExecuteTestAsync(spec, stoppingToken);
                    _telemetry.LastResult = result;
                    _telemetry.UpdateStage(PipelineStage.Result, spec.Name);
                    _telemetry.AddHistory(new TelemetrySession { Time = DateTimeOffset.Now.ToString("HH:mm:ss"), File = spec.Name, Passed = result.Passed, Details = result.Passed ? "PASS" : "FAIL" });
                    results.Add(result);
                    _logger.LogInformation("Sandbox result for {test}: {status}", spec.Name, result.Passed ? "PASS" : "FAIL");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Sandbox engine crashed while executing {test}", spec.Name);
                }
            }

            if (results.Any())
            {
                await _outputChannel.WriteAsync(results, stoppingToken);
            }
        }
    }

    private async Task<TestResult> ExecuteTestAsync(TestSpecification spec, CancellationToken cancellationToken)
    {
        var guid = Guid.NewGuid().ToString("N");
        var baseDir = Path.Combine(Directory.GetCurrentDirectory(), ".wingman", "temp", guid);

        try
        {
            Directory.CreateDirectory(baseDir);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(30));

            var lang = spec.Language.ToLowerInvariant();
            if (lang == "csharp")
            {
                var runner = new Wingman.Sandbox.Runners.CSharpRunner(_logger);
                return await runner.RunAsync(spec, baseDir, cts.Token);
            }
            else if (lang == "python")
            {
                var runner = new Wingman.Sandbox.Runners.PythonRunner(_logger);
                return await runner.RunAsync(spec, baseDir, cts.Token);
            }
            else if (lang == "typescript" || lang == "javascript")
            {
                var runner = new Wingman.Sandbox.Runners.TypeScriptRunner(_logger);
                return await runner.RunAsync(spec, baseDir, cts.Token);
            }
            else if (lang == "go")
            {
                var runner = new Wingman.Sandbox.Runners.GoRunner(_logger);
                return await runner.RunAsync(spec, baseDir, cts.Token);
            }
            else
            {
                return new TestResult
                {
                    TestName = spec.Name,
                    Passed = false,
                    ErrorMessage = $"Unsupported language: {spec.Language}"
                };
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(baseDir))
                {
                    Directory.Delete(baseDir, recursive: true);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to clean up temp directory {dir}", baseDir);
            }
        }
    }
}
