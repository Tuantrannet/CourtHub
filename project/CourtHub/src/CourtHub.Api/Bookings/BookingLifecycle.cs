using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CourtHub.Api.Bookings;

/// <summary>Time-driven status changes. Each is one conditional UPDATE, so several API instances can run it safely.</summary>
public static class BookingLifecycle
{
    public static Task<int> ExpireHoldsAsync(IQueryable<Booking> bookings, DateTime nowUtc, CancellationToken ct) =>
        bookings.Where(b => b.Status == BookingStatus.Held && b.HoldExpiresAt <= nowUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Expired), ct);

    public static Task<int> CompleteFinishedAsync(IQueryable<Booking> bookings, DateTime nowUtc, CancellationToken ct) =>
        bookings.Where(b => b.Status == BookingStatus.Confirmed && b.EndAt <= nowUtc)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Completed), ct);
}

public sealed class BookingLifecycleWorker(IServiceScopeFactory scopes, ILogger<BookingLifecycleWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CourtHubDbContext>();
                var expired = await BookingLifecycle.ExpireHoldsAsync(db.Bookings, DateTime.UtcNow, stoppingToken);
                var completed = await BookingLifecycle.CompleteFinishedAsync(db.Bookings, DateTime.UtcNow, stoppingToken);
                if (expired + completed > 0)
                    logger.LogInformation("Bookings updated: {Expired} expired, {Completed} completed.", expired, completed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A database outage must not stop the worker for good.
                logger.LogError(ex, "Could not update booking statuses; trying again in {Interval}.", Interval);
            }
        }
    }
}
