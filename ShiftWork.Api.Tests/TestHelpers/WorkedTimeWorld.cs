using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Tests.TestHelpers;

/// <summary>A New York company with two sites, seeded with local times.</summary>
public sealed class WorkedTimeWorld : IDisposable
{
    public const string CompanyId = "77";
    public const int SiteA = 1, SiteB = 2, AreaA = 11, AreaB = 12;
    public static readonly TimeZoneInfo Ny = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private readonly DbContextOptions<ShiftWorkContext> _options = new DbContextOptionsBuilder<ShiftWorkContext>()
        .UseTestDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;

    public ShiftWorkContext Db { get; }
    public FakeTimeProvider Clock { get; private set; } = new(new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero));

    /// <summary>A fake clock does not go back, so an earlier "now" is a new one.</summary>
    public void NowIs(DateTime utc) => Clock = new FakeTimeProvider(new DateTimeOffset(utc, TimeSpan.Zero));

    public WorkedTimeWorld()
    {
        Db = NewContext();
        Db.Companies.Add(new Company { CompanyId = CompanyId, Name = "Roofing", Address = "", PhoneNumber = "", Email = "c@x.com", TimeZone = "America/New_York" });
        Db.CompanySettings.Add(new CompanySettings { CompanyId = CompanyId, DefaultTimeZone = "America/New_York" });
        Site(SiteA, "1633 Broadway");
        Site(SiteB, "145 Broome St");
        Db.Areas.Add(new Area { AreaId = AreaA, Name = "Roof A", CompanyId = CompanyId, LocationId = SiteA });
        Db.Areas.Add(new Area { AreaId = AreaB, Name = "Roof B", CompanyId = CompanyId, LocationId = SiteB });
        Db.SaveChanges();
    }

    public ShiftWorkContext NewContext() => new(_options);
    public void Dispose() => Db.Dispose();

    public WorkedTimeService Service() => new(Db, new CompanySettingsService(Db), new CompanyTimeZoneService(Db), Clock);

    public PlannedShiftService Planned() => new(Db, new CompanyTimeZoneService(Db));

    public OvertimeOutlookService Outlook() =>
        new(Db, Service(), Planned(), new CompanySettingsService(Db), new CompanyTimeZoneService(Db), Clock);

    public ScheduleShiftSummaryService Summaries() =>
        new(Db, Service(), new CompanySettingsService(Db), new CompanyTimeZoneService(Db), Clock);

    public PayrollExportService Payroll() =>
        new(Db, Service(), new CompanySettingsService(Db), new CompanyTimeZoneService(Db), Clock);

    public MyHoursService MyHours() =>
        new(Db, Summaries(), new CompanySettingsService(Db), new CompanyTimeZoneService(Db), Clock);

    /// <summary>A cost code, and the areas that carry it.</summary>
    public void CostCode(int id, string code, string name, params int[] areas)
    {
        Db.CostCodes.Add(new CostCode { CostCodeId = id, CompanyId = CompanyId, Code = code, Name = name });
        Db.SaveChanges();
        foreach (var area in areas) Db.Areas.Single(a => a.AreaId == area).CostCodeId = id;
    }

    /// <summary>Approves a day as the approval screen does: with what the punches say now.</summary>
    public async Task Approve(int personId, DateOnly day, int? by = null)
    {
        await Db.SaveChangesAsync();
        var shifts = await Service().GetAsync(CompanyId, day, day, personId);
        Db.ShiftSummaryApprovals.Add(new ShiftSummaryApproval
        {
            CompanyId = CompanyId, PersonId = personId, Day = day.ToDateTime(TimeOnly.MinValue), Status = "approved", ApprovedBy = by,
            ApprovedMinutes = shifts.Sum(s => s.Shift.WorkedMinutes), ApprovedFingerprint = ShiftSummaryApprovalService.Fingerprint(shifts),
        });
        await Db.SaveChangesAsync();
    }

    public static DateTime Utc(int month, int day, int hour, int minute = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(2027, month, day, hour, minute, 0, DateTimeKind.Unspecified), Ny);

    public static DateTime Wall(int month, int day, int hour, int minute = 0) => new(2027, month, day, hour, minute, 0, DateTimeKind.Utc);

    public static DateOnly Day(int month, int day) => new(2027, month, day);

    public void Site(int id, string name, string companyId = CompanyId, string timeZone = "America/New_York") => Db.Locations.Add(new Location
    {
        LocationId = id, CompanyId = companyId, Name = name, Address = "1 Main", City = "", State = "", Country = "US",
        ZipCode = "00000", GeoCoordinates = "", RatioMax = 100, Status = "Active", TimeZone = timeZone,
    });

    public void Person(int id, string name, string companyId = CompanyId, string? email = null) => Db.Persons.Add(new Person
    {
        PersonId = id, CompanyId = companyId, Name = name, Email = email ?? $"p{id}@x.com", Status = "Active",
    });

    public ShiftEvent Punch(int personId, string type, DateTime atUtc, int? site = null, string? eventObject = null, string companyId = CompanyId)
    {
        var punch = new ShiftEvent
        {
            EventLogId = Guid.NewGuid(), CompanyId = companyId, PersonId = personId, EventType = type,
            EventDate = atUtc, LocationId = site, EventObject = eventObject,
        };
        Db.ShiftEvents.Add(punch);
        return punch;
    }

    public void Worked(int personId, DateTime inUtc, DateTime outUtc, int? site = null)
    {
        Punch(personId, "clockin", inUtc, site);
        Punch(personId, "clockout", outUtc, site);
    }

    public Schedule Schedule(int personId, DateTime wallStart, DateTime wallEnd, int? site, int? area = null, string status = "published")
    {
        var schedule = new Schedule
        {
            Name = "Shift", CompanyId = CompanyId, PersonId = personId.ToString(), LocationId = site, AreaId = area,
            StartDate = wallStart, EndDate = wallEnd, Status = status,
        };
        Db.Schedules.Add(schedule);
        return schedule;
    }

    public void ScheduleShift(int personId, DateTime wallStart, DateTime wallEnd, int site, int area = 0, string status = "published") =>
        Db.ScheduleShifts.Add(new ScheduleShift
        {
            ScheduleId = 900, CompanyId = CompanyId, PersonId = personId, LocationId = site, AreaId = area,
            StartDate = wallStart, EndDate = wallEnd, Status = status,
        });
}
