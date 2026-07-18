using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Wingman.Models;

namespace Wingman.Services;

public class OpenAiClient : BackgroundService
{
    private readonly TelemetryService _telemetry;
    private readonly ILogger<OpenAiClient> _logger;
    private readonly HttpClient _httpClient;
    private readonly ChannelReader<ContextPayload> _inputChannel;
    private readonly ChannelWriter<List<TestSpecification>> _outputChannel;

    private const string SystemPrompt = "You are Wingman, an ambient code verification assistant integrated into a developer's local environment. Your task: analyze code changes and generate precise, executable unit tests. Rules: 1. Generate tests ONLY for the exact modified functionality shown in the diff. 2. Match the existing test framework and naming conventions from the project context. 3. Include: happy path, edge cases, null/empty checks, boundary conditions. 4. Return ONLY valid JSON with this exact schema: { \"tests\": [{ \"name\": \"MethodName_ShouldBehavior_WhenCondition\", \"language\": \"csharp|python|typescript|go\", \"code\": \"complete test method body including assertions\" }] }. 5. Do NOT explain your reasoning. 6. Do NOT modify production code. 7. Do NOT include markdown code blocks in the JSON. 8. If the change is trivial (whitespace, comments), return empty tests array.";

    public OpenAiClient(
        ILogger<OpenAiClient> logger,
        HttpClient httpClient,
        ChannelReader<ContextPayload> inputChannel,
        ChannelWriter<List<TestSpecification>> outputChannel,
        TelemetryService telemetry)
    {
        _telemetry = telemetry;
        _logger = logger;
        _httpClient = httpClient;
        _inputChannel = inputChannel;
        _outputChannel = outputChannel;
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        var apiKey = Environment.GetEnvironmentVariable("WINGMAN_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogCritical("FATAL: WINGMAN_API_KEY environment variable is not set. Exiting gracefully.");
            Environment.Exit(1);
        }

        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var payload in _inputChannel.ReadAllAsync(stoppingToken))
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var tests = await ProcessPayloadAsync(payload, stoppingToken);
                sw.Stop();
                _telemetry.ApiDuration = sw.Elapsed;
                _telemetry.UpdateStage(PipelineStage.Sandboxing, payload.ModifiedFile);
                if (tests.Any())
                {
                    _logger.LogInformation("OpenAI API returned {count} tests for {file}", tests.Count, payload.ModifiedFile);
                    await _outputChannel.WriteAsync(tests, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "OpenAI API pipeline failed for {file}", payload.ModifiedFile);
            }
        }
    }

    private async Task<List<TestSpecification>> ProcessPayloadAsync(ContextPayload payload, CancellationToken cancellationToken)
    {
        var requestObj = new OpenAiRequest();
        requestObj.Messages.Add(new OpenAiMessage { Role = "system", Content = SystemPrompt });
        requestObj.Messages.Add(new OpenAiMessage { Role = "user", Content = JsonSerializer.Serialize(payload, WingmanJsonContext.Default.ContextPayload) });

        var jsonContent = JsonSerializer.Serialize(requestObj, WingmanJsonContext.Default.OpenAiRequest);
        var httpContent = new StringContent(jsonContent, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("https://api.openai.com/v1/chat/completions", httpContent, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("OpenAI API returned error: {code}", response.StatusCode);
            return new List<TestSpecification>();
        }

        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        
        try 
        {
            using var doc = JsonDocument.Parse(responseJson);
            var contentString = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
            if (string.IsNullOrWhiteSpace(contentString))
            {
                 return new List<TestSpecification>();
            }

            var apiResponse = JsonSerializer.Deserialize(contentString, WingmanJsonContext.Default.OpenAiResponse);
            if (apiResponse?.Tests == null)
            {
                 return new List<TestSpecification>();
            }

            var validTests = new List<TestSpecification>();
            foreach (var test in apiResponse.Tests)
            {
                if (!string.IsNullOrWhiteSpace(test.Name) && 
                    !string.IsNullOrWhiteSpace(test.Code) && 
                    !string.IsNullOrWhiteSpace(test.Language))
                {
                    validTests.Add(test);
                }
            }
            return validTests;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse JSON response from OpenAI.");
            return new List<TestSpecification>();
        }
    }
}
