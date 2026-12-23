using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using AutoMapper;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.ShiftEvents;

/// <summary>
/// One tap counts once, also when the same punch arrives several times at the same instant.
/// Each request has its own context, as on the server. Only PostgreSQL can show this.
/// </summary>
public class PunchOnceTests
{
    private const string Company = "once-co";
    private const int Ana = 1;
    private const int Site = 10;
    private const string Tag = "tag-once";
    private const int AtOnce = 8;

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly IMapper _mapper = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfiles>()).CreateMapper();

    public PunchOnceTests()
    {
        using var db = Context();
        db.Companies.Add(new Company { CompanyId = Company, Name = "O", Address = "", PhoneNumber = "", Email = "o@example.test", TimeZone = "UTC" });
        db.Persons.Add(new Person { PersonId = Ana, CompanyId = Company, Name = "Ana", Email = "a@example.test", Status = "Active" });
        db.Locations.Add(new Location
        {
            LocationId = Site, CompanyId = Company, Name = "Site", Address = "", City = "", State = "", Country = "US",
            ZipCode = "00000", GeoCoordinates = "{}", RatioMax = 100, Status = "Active", TimeZone = "UTC",
            RequirePin = false, NfcTagKey = Tag,
        });
        db.SaveChanges();
    }

    /// <summary>Holds every write back a moment, so requests sent together overlap as they can in real life.</summary>
    private sealed class Slow : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await Task.Delay(300, cancellationToken);
            return result;
        }
    }

    private ShiftWorkContext Context(bool slow = false)
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>().UseTestDatabase(_database);
        if (slow) options.AddInterceptors(new Slow());
        return new ShiftWorkContext(options.Options);
    }

    private ShiftEventService ShiftEvents(ShiftWorkContext db) => new(db, _mapper,
        new PeopleService(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object),
        new Mock<ICompanySettingsService>().Object);

    private async Task FromKiosk(string type, DateTime? at = null, Guid? id = null)
    {
        await using var db = Context(slow: true);
        await new KioskService(db, ShiftEvents(db)).ClockFromKioskAsync(Company, new KioskClockRequest
        {
            PersonId = Ana, EventType = type, LocationId = Site, EventDate = at, EventLogId = id ?? Guid.NewGuid(), KioskDevice = "k1",
        });
    }

    private async Task FromApp(DateTime at)
    {
        await using var db = Context(slow: true);
        try
        {
            await ShiftEvents(db).CreateShiftEventAsync(new ShiftEventDto
            {
                EventLogId = Guid.NewGuid(), CompanyId = Company, PersonId = Ana, EventType = "clockin", EventDate = at,
            });
        }
        catch (InvalidOperationException)
        {
            // Told that the person is already clocked in: fine, as long as only one is kept.
        }
    }

    private async Task FromPhone(DateTime at, Guid? id = null)
    {
        await using var db = Context(slow: true);
        await new PhonePunchService(db, ShiftEvents(db), new ConfigurationBuilder().Build()).PunchAsync(Company, Ana, new PhonePunchRequest
        {
            PersonId = Ana, EventType = "clockin", LocationId = Site, EventDate = at, EventLogId = id ?? Guid.NewGuid(),
        });
    }

    [PostgresFact]
    public async Task IdenticalClockInsOnThePhoneRoute_CountOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-3);

        await Together(AtOnce, _ => FromPhone(at));

        Assert.Single(await Stored());
    }

    [PostgresFact]
    public async Task TheSamePunchSentAgainAndAgainAtOnce_CountsOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-3);
        var id = Guid.NewGuid();

        await Together(AtOnce, _ => FromPhone(at, id));

        Assert.Single(await Stored());
    }

    [PostgresFact]
    public async Task TheSameClockInFromThePhoneRouteAndATablet_CountsOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-3);

        await Together(AtOnce, i => i % 2 == 0 ? FromPhone(at) : FromKiosk("ClockIn", at));

        Assert.Single(await Stored());
    }

    // On the phone's own service, where a refusal is also written down: once, and without failing.
    [PostgresFact]
    public async Task ARefusedPhonePunchArrivingManyTimesAtOnce_IsListedOnce()
    {
        var id = Guid.NewGuid();
        var at = DateTime.UtcNow;

        await Together(AtOnce, async _ =>
        {
            await using var db = Context(slow: true);
            var refused = await Assert.ThrowsAsync<PhonePunchRejectedException>(() =>
                new PhonePunchService(db, ShiftEvents(db), new ConfigurationBuilder().Build()).PunchAsync(Company, Ana,
                    new PhonePunchRequest { PersonId = Ana, EventType = "clockout", LocationId = Site, EventDate = at, EventLogId = id }));
            Assert.True(refused.Code is "NOT_ON_SHIFT" or "punch_refused");
        });

        await using var check = Context();
        Assert.Single(await check.KioskRefusedPunches.ToListAsync());
    }

    [PostgresFact]
    public async Task ARefusedPunchFromAnOlderApp_SentTwiceAtOnce_IsListedOnceWithoutFailing()
    {
        var at = DateTime.UtcNow.AddDays(-9);

        await Together(AtOnce, async _ =>
        {
            await using var db = Context(slow: true);
            await ShiftEvents(db).HoldRefusedPhonePunchAsync(
                new ShiftEventDto { CompanyId = Company, PersonId = Ana, EventType = "clockin", EventDate = at }, "too_old");
        });

        await using var check = Context();
        Assert.Single(await check.KioskRefusedPunches.ToListAsync());
    }

    private async Task<NfcPunchResponse> FromTag(DateTime at)
    {
        await using var db = Context(slow: true);
        var people = new PeopleService(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object);
        var nfc = new NfcPunchService(db, ShiftEvents(db), people, new MemoryCache(new MemoryCacheOptions()));
        return await nfc.PunchAsync(Company, Ana, new NfcPunchRequest { TagKey = Tag, EventLogId = Guid.NewGuid(), EventDate = at });
    }

    private async Task<List<ShiftEvent>> Stored()
    {
        await using var db = Context();
        return await db.ShiftEvents.AsNoTracking().OrderBy(e => e.EventDate).ToListAsync();
    }

    private static Task Together(int count, Func<int, Task> send) =>
        Task.WhenAll(Enumerable.Range(0, count).Select(i => Task.Run(() => send(i))));

    [PostgresFact]
    public async Task IdenticalClockInsFromATablet_CountOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-1);

        await Together(AtOnce, _ => FromKiosk("ClockIn", at));

        Assert.Single(await Stored());
    }

    [PostgresFact]
    public async Task IdenticalClockInsFromTheApp_CountOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-1);

        await Together(AtOnce, _ => FromApp(at));

        Assert.Single(await Stored());
    }

    [PostgresFact]
    public async Task TheSameClockInFromTheAppAndATablet_CountsOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-1);

        await Together(AtOnce, i => i % 2 == 0 ? FromApp(at) : FromKiosk("ClockIn", at));

        Assert.Single(await Stored());
    }

    [PostgresFact]
    public async Task IdenticalTagTaps_CountOnce()
    {
        var at = DateTime.UtcNow.AddMinutes(-1);

        await Together(AtOnce, _ => FromTag(at));

        Assert.Single(await Stored());
    }

    [Fact]
    public async Task TagTapsKeptHoursApartAndSentTogether_AreBothRecorded()
    {
        var clockedIn = DateTime.UtcNow.AddHours(-9);

        await FromTag(clockedIn);
        var second = await FromTag(clockedIn.AddHours(8));

        Assert.False(second.Repeated);
        Assert.Equal(new[] { "clockin", "clockout" }, (await Stored()).Select(e => e.EventType));
    }

    [Fact]
    public async Task ATabletPunchThatArrivesLate_DoesNotUndoALaterOne()
    {
        await FromKiosk("ClockOut", DateTime.UtcNow.AddMinutes(-5));
        await FromKiosk("ClockIn", DateTime.UtcNow.AddHours(-8));

        await using var db = Context();
        Assert.Equal("OffShift", (await db.Persons.AsNoTracking().SingleAsync()).StatusShiftWork);
        Assert.Equal(2, await db.ShiftEvents.CountAsync());
    }

    [Fact]
    public async Task ClockInOutAndInAgainWithinAMinute_AreThreePunches()
    {
        var at = DateTime.UtcNow.AddMinutes(-3);

        await FromKiosk("ClockIn", at);
        await FromKiosk("ClockOut", at.AddSeconds(10));
        await FromKiosk("ClockIn", at.AddSeconds(20));

        Assert.Equal(3, (await Stored()).Count);
    }
}
