using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Spectre.Console;
using Spectre.Console.Rendering;
using Wingman.Config;
using Wingman.Models;
using Wingman.Services;

namespace Wingman.UI;

public class TuiDashboard : BackgroundService
{
    private readonly IHostApplicationLifetime _appLifetime;
    private readonly TelemetryService _telemetry;
    private readonly WingmanConfig _config;
    private readonly ChannelReader<List<TestResult>> _resultChannel;
    private readonly Layout _layout;

    public TuiDashboard(
        IHostApplicationLifetime appLifetime,
        TelemetryService telemetry,
        IOptions<WingmanConfig> config,
        ChannelReader<List<TestResult>> resultChannel)
    {
        _appLifetime = appLifetime;
        _telemetry = telemetry;
        _config = config.Value;
        _resultChannel = resultChannel;

        _layout = new Layout("Root")
            .SplitRows(
                new Layout("Header"),
                new Layout("Main").SplitColumns(
                    new Layout("Left"),
                    new Layout("Right")
                ),
                new Layout("Footer")
            );
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            AnsiConsole.Clear();
            _appLifetime.StopApplication();
        };

        _ = Task.Run(() => HandleKeyboard(stoppingToken), stoppingToken);

        await AnsiConsole.Live(_layout)
            .StartAsync(async ctx =>
            {
                void OnStateChanged()
                {
                    UpdateLayout();
                    ctx.Refresh();
                }

                _telemetry.OnStateChanged += OnStateChanged;

                try
                {
                    while (!stoppingToken.IsCancellationRequested)
                    {
                        UpdateLayout();
                        ctx.Refresh();
                        await Task.Delay(250, stoppingToken);
                    }
                }
                catch (TaskCanceledException) { }
                finally
                {
                    _telemetry.OnStateChanged -= OnStateChanged;
                }
            });
    }

    private void HandleKeyboard(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (Console.KeyAvailable)
            {
                var key = Console.ReadKey(intercept: true);
                if ((key.Modifiers & ConsoleModifiers.Control) != 0 && key.Key == ConsoleKey.C)
                {
                    AnsiConsole.Clear();
                    _appLifetime.StopApplication();
                    break;
                }
                else if (key.Key == ConsoleKey.R)
                {
                    _telemetry.ForceRefresh();
                }
            }
            Thread.Sleep(50);
        }
    }

    private void UpdateLayout()
    {
        // Header
        var header = new Panel(new Markup("[bold yellow]WINGMAN v1.0.0[/] [grey]─────────────────────────────────[/] [bold red]\\[LIVE][/]"))
            .Border(BoxBorder.None);
        var projectInfo = new Markup($"  Project: [blue]TestProject[/]          Branch: [blue]main[/]\n  Framework: [blue].NET 10.0[/]          Language: [blue]C#[/]");
        _layout["Header"].Update(new Rows(header, projectInfo));

        // Left: Current Session
        var stage = _telemetry.CurrentStage;
        var isIdle = stage == PipelineStage.Idle;
        var isWatching = stage == PipelineStage.Watching;
        var isProcessing = stage > PipelineStage.Watching && stage < PipelineStage.Result;
        
        var statusColor = isIdle || isWatching ? "yellow" : isProcessing ? "blue" : _telemetry.LastResult?.Passed == true ? "green" : "red";
        var statusIcon = isIdle || isWatching ? "🟡" : isProcessing ? "🔵" : _telemetry.LastResult?.Passed == true ? "🟢" : "🔴";
        var statusText = isIdle ? "IDLE" : isWatching ? "WATCHING" : "PROCESSING";

        string currentFile = string.IsNullOrEmpty(_telemetry.LastFileModified) ? "None" : Path.GetFileName(_telemetry.LastFileModified);

        var sessionPanel = new Panel(new Rows(
            new Markup($"  [{statusIcon}] [{statusColor} bold]{statusText}[/]  Monitoring files..."),
            new Markup(""),
            new Markup($"  Last Activity: {_telemetry.LastActivity.ToLocalTime():HH:mm:ss}"),
            new Markup($"  Modified: [white]{currentFile}[/]"),
            new Markup(""),
            BuildPipelineStatus()
        )).Header("CURRENT SESSION").Expand();

        _layout["Left"].Update(sessionPanel);

        // Right: History
        var historyRows = new List<IRenderable>();
        foreach (var item in _telemetry.History.Reverse().Take(10))
        {
            var icon = item.Passed ? "✅" : "❌";
            var color = item.Passed ? "green" : "red";
            historyRows.Add(new Markup($"  {item.Time}  {Path.GetFileName(item.File),-20} [{color}]{icon} {item.Details}[/]"));
        }
        if (!historyRows.Any()) historyRows.Add(new Markup("  [grey]No history yet...[/]"));

        var historyPanel = new Panel(new Rows(historyRows)).Header("SESSION HISTORY").Expand();
        _layout["Right"].Update(historyPanel);

        // Footer
        _layout["Footer"].Update(new Markup("  [grey]\\[Ctrl+C] Exit  \\[R] Refresh  \\[D] Details  \\[S] Settings[/]"));
    }

    private IRenderable BuildPipelineStatus()
    {
        var stage = _telemetry.CurrentStage;
        
        string Check(PipelineStage required) => stage > required ? "[green]✓[/]" : stage == required ? "[blue]>[/]" : "[grey] [/]";
        string Style(PipelineStage required) => stage > required ? "white" : stage == required ? "blue bold" : "grey";

        var rows = new List<IRenderable>
        {
            new Markup($"  {Check(PipelineStage.Watching)} [{Style(PipelineStage.Watching)}]File Watcher[/]"),
            new Markup($"  {Check(PipelineStage.Diffing)} [{Style(PipelineStage.Diffing)}]Git Diff Extractor[/]"),
            new Markup($"  {Check(PipelineStage.Assembling)} [{Style(PipelineStage.Assembling)}]Context Assembler[/]"),
            new Markup($"  {Check(PipelineStage.ApiCall)} [{Style(PipelineStage.ApiCall)}]OpenAI API ({_telemetry.ApiDuration.TotalMilliseconds:F0}ms)[/]"),
            new Markup($"  {Check(PipelineStage.Sandboxing)} [{Style(PipelineStage.Sandboxing)}]Sandbox Engine[/]")
        };

        if (stage == PipelineStage.Result && _telemetry.LastResult != null)
        {
            rows.Add(new Markup(""));
            var res = _telemetry.LastResult;
            if (res.Passed)
            {
                rows.Add(new Markup($"  RESULT: [green bold]✅ SUCCESS[/]"));
                rows.Add(new Markup($"  Tests: passed in {res.ExecutionTime.TotalMilliseconds:F0}ms"));
            }
            else
            {
                rows.Add(new Markup($"  RESULT: [red bold]❌ FAIL[/]"));
                var err = res.ErrorMessage?.Split('\n').FirstOrDefault() ?? "Unknown error";
                if (err.Length > 50) err = err.Substring(0, 47) + "...";
                rows.Add(new Markup($"  Error: {err}"));
            }
        }

        return new Panel(new Rows(rows)).Header("PIPELINE STATUS").Expand();
    }
}
