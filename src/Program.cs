using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Wingman.Models;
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
        builder.Logging.AddConsole(); 

        // Channels
        var channel = Channel.CreateUnbounded<FileChangeEvent>();
        builder.Services.AddSingleton(channel.Writer);
        builder.Services.AddSingleton(channel.Reader);

        // Minimal configuration mock for testing Prompt 1
        var config = new WingmanConfig();
        config.Watch.Extensions = new List<string> { ".cs", ".py", ".ts", ".js", ".go" };
        
        // Very basic CLI parsing to get the watched directory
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

        builder.Services.AddSingleton<GitDiffExtractor>();
        builder.Services.AddSingleton<ContextAssembler>();
        builder.Services.AddSingleton<SandboxEngine>();
        builder.Services.AddSingleton<TelemetryService>();
        
        builder.Services.AddHttpClient<OpenAiClient>();

        var app = builder.Build();
        
        await app.RunAsync();
    }
}
