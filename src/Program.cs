using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Wingman.Models;
using Wingman.Services;
using Wingman.Config;
using Wingman.Resilience;

namespace Wingman;

class Program
{
    static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        // Logging
        builder.Logging.ClearProviders();
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("Wingman", LogLevel.Warning);
        
        // Channels
        var fileChangeEventChannel = Channel.CreateUnbounded<FileChangeEvent>();
        builder.Services.AddSingleton(fileChangeEventChannel.Writer);
        builder.Services.AddSingleton(fileChangeEventChannel.Reader);

        var gitDiffResultChannel = Channel.CreateUnbounded<GitDiffResult>();
        builder.Services.AddSingleton(gitDiffResultChannel.Writer);
        builder.Services.AddSingleton(gitDiffResultChannel.Reader);

        var contextPayloadChannel = Channel.CreateUnbounded<ContextPayload>();
        builder.Services.AddSingleton(contextPayloadChannel.Writer);
        builder.Services.AddSingleton(contextPayloadChannel.Reader);

        var testSpecificationChannel = Channel.CreateUnbounded<List<TestSpecification>>();
        builder.Services.AddSingleton(testSpecificationChannel.Writer);
        builder.Services.AddSingleton(testSpecificationChannel.Reader);

        var testResultChannel = Channel.CreateUnbounded<List<TestResult>>();
        builder.Services.AddSingleton(testResultChannel.Writer);
        builder.Services.AddSingleton(testResultChannel.Reader);

        // Minimal configuration mock for testing
        var config = new WingmanConfig();
        config.Watch.Extensions = new List<string> { ".cs", ".py", ".ts", ".js", ".go" };
        
        if (args.Length >= 2 && args[0] == "watch")
        {
            config.Watch.Directories.Add(Path.GetFullPath(args[1]));
        }
        else
        {
            config.Watch.Directories.Add(Directory.GetCurrentDirectory());
        }

        builder.Services.AddSingleton(Options.Create(config));

        // Service Registration
        builder.Services.AddHostedService<FileWatcherService>();
        builder.Services.AddHostedService<GitDiffExtractor>();
        builder.Services.AddHostedService<ContextAssembler>();
        builder.Services.AddHostedService<OpenAiClient>();
        builder.Services.AddHostedService<Wingman.Sandbox.SandboxEngine>();
        builder.Services.AddHostedService<Wingman.UI.TuiDashboard>();

        builder.Services.AddSingleton<TelemetryService>();
        
        builder.Services.AddTransient<RateLimiterHandler>();
        
        builder.Services.AddHttpClient<OpenAiClient>()
            .AddHttpMessageHandler<RateLimiterHandler>()
            .AddWingmanResilience();

        var app = builder.Build();
        
        await app.RunAsync();
    }
}
