using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Wingman.Services;
using Wingman.Config;

namespace Wingman;

class Program
{
    static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        // Logging
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(); // Assuming Serilog will be added later

        // Configuration
        // TODO: Load from .wingman/config.yaml and environment variables

        // Service Registration
        builder.Services.AddHostedService<FileWatcherService>();
        builder.Services.AddHostedService<TuiDashboard>();

        builder.Services.AddSingleton<GitDiffExtractor>();
        builder.Services.AddSingleton<ContextAssembler>();
        builder.Services.AddSingleton<SandboxEngine>();
        builder.Services.AddSingleton<TelemetryService>();
        
        // HttpClient Registration for OpenAiClient
        builder.Services.AddHttpClient<OpenAiClient>();

        var app = builder.Build();
        
        await app.RunAsync();
    }
}
