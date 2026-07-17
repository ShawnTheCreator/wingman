using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Wingman.Services;

public class TuiDashboard : BackgroundService
{
    private readonly ILogger<TuiDashboard> _logger;

    public TuiDashboard(ILogger<TuiDashboard> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.CompletedTask;
    }
}
