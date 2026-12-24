using Microsoft.Extensions.Options;
using SorterHome.Infrastructure.Database;
using SorterHome.Infrastructure.Items;

namespace SorterHome.Api.Items;

/// <summary>
/// Fills the search fields of the items saved before they existed, or with an older version of the
/// rules (<see cref="ItemSearchKeys"/>), when the API starts. It runs in the background, so the API
/// starts and answers even when the database cannot be reached: then it logs the error and tries
/// again, waiting a little longer each time (up to <see cref="SearchKeysBackfillOptions.MaxRetryDelay"/>),
/// until it succeeds or the API stops. /api/health is not affected. When the pass ends, the search
/// is ready (<see cref="SearchReadiness"/>).
/// </summary>
public sealed class SearchKeysBackfill(
    IServiceScopeFactory scopes,
    SearchReadiness readiness,
    IOptions<SearchKeysBackfillOptions> options,
    ILogger<SearchKeysBackfill> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = options.Value.FirstRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<SorterHomeDbContext>();
                var pass = await ItemSearchKeys.UpdateStaleAsync(db, stoppingToken);
                logger.LogInformation(
                    "The search keys of the items are up to date: {Updated} items updated, {Skipped} skipped because they changed meanwhile.",
                    pass.Updated,
                    pass.Skipped);
                readiness.MarkReady();
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                // Usually the database cannot be reached yet. The API keeps running.
                logger.LogWarning(
                    exception,
                    "Couldn't update the search keys of the items; trying again in {Delay}.",
                    delay);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, options.Value.MaxRetryDelay.Ticks));
        }
    }
}

/// <summary>Whether the search fields of every item are up to date, so the search can answer.</summary>
public sealed class SearchReadiness
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsReady => ready.Task.IsCompleted;

    public void MarkReady() => ready.TrySetResult();

    /// <summary>Waits until the search is ready, at most <paramref name="timeout"/>. Returns whether it is.</summary>
    public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await ready.Task.WaitAsync(timeout, cancellationToken);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}

/// <summary>Settings of <see cref="SearchKeysBackfill"/> (section "SearchKeysBackfill" of the configuration).</summary>
public sealed class SearchKeysBackfillOptions
{
    public const string Section = "SearchKeysBackfill";

    /// <summary>The wait after the first failure; it doubles after each failure.</summary>
    public TimeSpan FirstRetryDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>The longest wait between two tries.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How long a search waits for the fields to be ready before it answers 503.</summary>
    public TimeSpan SearchWait { get; set; } = TimeSpan.FromSeconds(5);
}
