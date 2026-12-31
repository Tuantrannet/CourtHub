using System.Diagnostics;
using CourtHub.Api.Data;
using CourtHub.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace CourtHub.Api.Tests;

/// <summary>Checks the database rule on its own, with no API logic in front of it.</summary>
public sealed class BookingOverlapConstraintTests(ApiFixture api, ITestOutputHelper output) : IClassFixture<ApiFixture>
{
    private static readonly DateTime Day = DateTime.UtcNow.Date.AddDays(3);

    private sealed record Setup(Guid ClubId, Guid CourtId, Guid OtherCourtId, Guid PlayerId);

    private async Task<Setup> NewCourtsAsync()
    {
        var owner = await api.SignInAsync();
        var clubId = await ApiFixture.CreateClubAsync(owner);
        var courts = new[] { "Sân 1", "Sân 2" }.Select(n => new Court { Id = Guid.NewGuid(), ClubId = clubId, Name = n }).ToArray();
        await api.WithDbAsync(db => { db.Courts.AddRange(courts); return db.SaveChangesAsync(); });
        return new Setup(clubId, courts[0].Id, courts[1].Id, owner.UserId);
    }

    /// <returns>True when stored, false when the overlap constraint refused it.</returns>
    private Task<bool> TryBookAsync(Setup s, double from, double to, BookingStatus status = BookingStatus.Confirmed, bool otherCourt = false) =>
        api.WithDbAsync(async db =>
        {
            db.Bookings.Add(new Booking
            {
                Id = Guid.NewGuid(), ClubId = s.ClubId, CourtId = otherCourt ? s.OtherCourtId : s.CourtId, PlayerId = s.PlayerId,
                StartAt = Day.AddHours(from), EndAt = Day.AddHours(to), Status = status, CreatedAt = DateTime.UtcNow
            });
            try
            {
                await db.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation(CourtHubDbContext.BookingOverlapConstraint) || ex.IsSerializationConflict())
            {
                return false;
            }
        });

    [Theory]
    [InlineData(18, 20, false)] // same time
    [InlineData(19, 21, false)] // starts inside: a unique index on StartAt would miss this
    [InlineData(17, 19, false)] // ends inside
    [InlineData(18.5, 19.5, false)] // contained
    [InlineData(17, 21, false)] // contains
    [InlineData(20, 21, true)] // back to back, after
    [InlineData(17, 18, true)] // back to back, before
    public async Task Overlap_on_one_court_is_refused(double from, double to, bool allowed)
    {
        var s = await NewCourtsAsync();
        Assert.True(await TryBookAsync(s, 18, 20));
        Assert.Equal(allowed, await TryBookAsync(s, from, to));
        Assert.True(await TryBookAsync(s, from, to, otherCourt: true));
    }

    [Theory]
    [InlineData(BookingStatus.Held, false)]
    [InlineData(BookingStatus.Confirmed, false)]
    [InlineData(BookingStatus.Cancelled, true)]
    [InlineData(BookingStatus.Expired, true)]
    [InlineData(BookingStatus.Completed, true)]
    public async Task Only_held_and_confirmed_bookings_occupy_the_court(BookingStatus existing, bool allowed)
    {
        var s = await NewCourtsAsync();
        Assert.True(await TryBookAsync(s, 18, 20, existing));
        Assert.Equal(allowed, await TryBookAsync(s, 18, 20, BookingStatus.Held));
    }

    [Fact]
    public async Task Twenty_simultaneous_inserts_store_exactly_one_booking()
    {
        for (var round = 0; round < 3; round++)
        {
            var s = await NewCourtsAsync();
            var watch = Stopwatch.StartNew();
            var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => TryBookAsync(s, 18 + i % 2 * 0.5, 20)));
            output.WriteLine($"round {round}: {watch.ElapsedMilliseconds} ms");

            Assert.Single(results, stored => stored);
            Assert.Equal(1, await api.WithDbAsync(db => db.Bookings.CountAsync(b => b.CourtId == s.CourtId)));
        }
    }
}
