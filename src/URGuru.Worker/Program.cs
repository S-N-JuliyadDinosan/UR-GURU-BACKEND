using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// SCAFFOLD: the worker deliberately does not dispatch financial, exam or notification events.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<ScaffoldWorker>();
await builder.Build().RunAsync();

public sealed class ScaffoldWorker(ILogger<ScaffoldWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogWarning("UR GURU Worker is a placeholder. Outbox dispatching is NOT implemented.");
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal host shutdown.
        }
    }
}
