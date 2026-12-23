using System.Security.Claims;
using Moq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Authorization;

/// <summary>
/// A foreman is a member whose role lacks locations.all. He is assigned "Mine"; "Theirs" must be to him as if it did
/// not exist, and his own shift at "Away" stays his to see.
/// </summary>
public sealed class SiteScopeTests : IDisposable
{
    private const string C = "scope-a";
    private const int Mine = 1, Theirs = 2, Away = 3, Fore = 10, Ana = 11, Bo = 12, Boss = 13;
    private const int AnaShift = 100, BoShift = 200, OwnShift = 300;
    private static readonly Guid AnaPunch = new("00000000-0000-0000-0000-000000000011"), BoPunch = new("00000000-0000-0000-0000-000000000012"),
        MineReport = new("00000000-0000-0000-0000-000000000001"), TheirReport = new("00000000-0000-0000-0000-000000000002"),
        BoCredential = new("00000000-0000-0000-0000-000000000022"), TheirBulletin = new("00000000-0000-0000-0000-000000000032");
    private static readonly DateTime Today = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
    private static readonly string Yesterday = Today.AddDays(-1).ToString("yyyy-MM-dd");

    private readonly ApiPipeline _api = new();

    public SiteScopeTests()
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        db.Companies.Add(new Company { CompanyId = C, Name = C, Address = "", PhoneNumber = "", Email = "a@example.test", TimeZone = "UTC" });
        db.CompanySettings.Add(new CompanySettings { CompanyId = C, DefaultTimeZone = "UTC" });
        foreach (var (id, name) in new[] { (Mine, "Mine"), (Theirs, "Theirs"), (Away, "Away") })
            db.Locations.Add(new Location { LocationId = id, CompanyId = C, Name = name, Address = "1 Main", City = "", State = "", Country = "US", ZipCode = "0", GeoCoordinates = "", RatioMax = 100, Status = "Active", TimeZone = "UTC" });
        db.Areas.Add(new Area { AreaId = 11, CompanyId = C, LocationId = Mine, Name = "Mine A" });
        db.Areas.Add(new Area { AreaId = 12, CompanyId = C, LocationId = Theirs, Name = "Theirs A" });
        foreach (var (id, name) in new[] { (Fore, "fore"), (Ana, "ana"), (Bo, "bo"), (Boss, "boss") })
            db.Persons.Add(new Person { PersonId = id, CompanyId = C, Name = name, Email = $"{name}@example.test", Status = "Active" });

        foreach (var (id, person, site, day) in new[] { (AnaShift, Ana, Mine, 3), (BoShift, Bo, Theirs, 3), (OwnShift, Fore, Away, 4) })
        {
            var start = Today.AddDays(day).AddHours(7);
            db.Schedules.Add(new Schedule { ScheduleId = id, CompanyId = C, Name = "Shift", PersonId = person.ToString(), LocationId = site, StartDate = start, EndDate = start.AddHours(8), Status = "published" });
            db.ScheduleShifts.Add(new ScheduleShift { ScheduleShiftId = id, ScheduleId = id, CompanyId = C, PersonId = person, LocationId = site, AreaId = site == Mine ? 11 : 12, StartDate = start, EndDate = start.AddHours(8), Status = "published", Notes = "" });
        }
        foreach (var (id, person, site) in new[] { (AnaPunch, Ana, Mine), (BoPunch, Bo, Theirs) })
            db.ShiftEvents.Add(new ShiftEvent { EventLogId = id, CompanyId = C, PersonId = person, LocationId = site, EventType = "clockin", EventDate = Today.AddDays(-1).AddHours(7) });
        foreach (var (id, person) in new[] { (1, Ana), (2, Bo) })
            db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = id, CompanyId = C, PersonId = person, Type = "PTO", Status = "Pending", StartDate = Today.AddDays(30), EndDate = Today.AddDays(30) });
        foreach (var (id, person) in new[] { (Guid.NewGuid(), Ana), (BoCredential, Bo) })
            db.Credentials.Add(new Credential { CredentialId = id, CompanyId = C, PersonId = person, Name = "OSHA", ExpiryDate = Today.AddDays(10) });
        foreach (var (id, site) in new (Guid, int?)[] { (Guid.NewGuid(), null), (Guid.NewGuid(), Mine), (TheirBulletin, Theirs) })
            db.Bulletins.Add(new Bulletin { BulletinId = id, CompanyId = C, LocationId = site, Title = "t", Content = "c", Status = "Published", CreatedByPersonId = Boss });
        foreach (var (id, site) in new[] { (MineReport, Mine), (TheirReport, Theirs) })
            db.LocationDailyReports.Add(new LocationDailyReport { ReportId = id, CompanyId = C, LocationId = site, ReportDate = DateOnly.FromDateTime(Today.AddDays(-1)) });
        db.KioskRefusedPunches.Add(new KioskRefusedPunch { KioskRefusedPunchId = 2, CompanyId = C, PersonId = Bo, LocationId = Theirs, EventType = "clockin", EventDate = Today.AddHours(1), Reason = "inactive", RecordedAt = Today });
        db.SaveChanges();

        new PermissionSeedService(db).SeedAsync().GetAwaiter().GetResult();
        var all = db.Permissions.ToList();
        Member(db, "fore", "Foreman", all.Where(p => p.Key != "locations.all"));
        Member(db, "boss", "Office", all);
        db.UserLocationScopes.Add(new UserLocationScope { CompanyId = C, CompanyUserId = "cu-fore", LocationId = Mine });
        db.SaveChanges();
    }

    public void Dispose() => _api.Dispose();

    private static void Member(ShiftWorkContext db, string name, string roleName, IEnumerable<Permission> permissions)
    {
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = $"cu-{name}", Uid = $"{name}-uid", Email = $"{name}@example.test", DisplayName = name, CompanyId = C, IsActive = true });
        var role = new Role { CompanyId = C, Name = roleName, Description = "", Status = "Active" };
        db.Add(role);
        db.SaveChanges();
        foreach (var permission in permissions) db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        db.UserRoles.Add(new UserRole { CompanyUserId = $"cu-{name}", CompanyId = C, RoleId = role.RoleId });
    }

    private HttpClient As(string name)
    {
        var client = _api.CreateClient();
        var id = name == "fore" ? Fore : name == "kim" ? Cleaner : Boss;
        var person = new Person { PersonId = id, CompanyId = C, Email = $"{name}@example.test" };
        var token = ApiToken.Create(person, $"{name}-uid", _api.Services.GetRequiredService<SigningKeys>().Current, 1);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path.StartsWith("/") ? path : $"/api/companies/{C}/{path}");
        if (body != null) request.Content = JsonContent.Create(body);
        return client.SendAsync(request);
    }

    private async Task<JsonElement> Read(string who, string path, string method = "GET", object? body = null)
    {
        var response = await Send(As(who), method, path, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{method} {path} as {who}: {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    private static IEnumerable<JsonElement> Items(JsonElement list) =>
        list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : list.GetProperty("items").EnumerateArray();

    private async Task<int[]> Numbers(string who, string path, string field) =>
        Items(await Read(who, path)).Select(e => e.GetProperty(field).ValueKind == JsonValueKind.String
            ? int.Parse(e.GetProperty(field).GetString()!) : e.GetProperty(field).GetInt32()).Distinct().Order().ToArray();

    private T Db<T>(Func<ShiftWorkContext, T> read)
    {
        using var scope = _api.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<ShiftWorkContext>());
    }

    private static string Range => $"startDate={Today.AddDays(-7):yyyy-MM-dd}&endDate={Today.AddDays(14):yyyy-MM-dd}";

    [Theory]
    [InlineData("schedules", "scheduleId", new[] { AnaShift, OwnShift })]
    [InlineData("schedules/paged", "scheduleId", new[] { AnaShift, OwnShift })]
    [InlineData("schedules/search", "scheduleId", new[] { AnaShift, OwnShift })]
    [InlineData("scheduleshifts", "scheduleShiftId", new[] { AnaShift, OwnShift })]
    [InlineData("scheduleshifts/paged", "scheduleShiftId", new[] { AnaShift, OwnShift })]
    [InlineData("shiftevents", "personId", new[] { Ana })]
    [InlineData("shiftevents/eventtype/clockin", "personId", new[] { Ana })]
    [InlineData("shiftevents/person/12", "personId", new int[0])]
    [InlineData("people", "personId", new[] { Fore, Ana })]
    [InlineData("locations", "locationId", new[] { Mine, Away })]
    [InlineData("areas", "areaId", new[] { 11 })]
    [InlineData("timeoff-requests", "personId", new[] { Ana })]
    [InlineData("credentials", "personId", new[] { Ana })]
    [InlineData("credentials/expiring", "personId", new[] { Ana })]
    public async Task AForemansListsHoldHisSitesAndHisOwn(string path, string field, int[] expected)
    {
        Assert.Equal(expected, await Numbers("fore", path, field));
    }

    [Fact]
    public async Task HoursRefusedPunchesAndBulletinsLeaveOtherSitesOut()
    {
        var hours = await Read("fore", $"scheduleshiftsummaries?{Range}");
        Assert.DoesNotContain(Items(hours), r => r.GetProperty("personId").GetInt32() == Bo);
        Assert.Contains(Items(hours), r => r.GetProperty("personId").GetInt32() == Ana);
        Assert.Empty(Items(await Read("fore", "kiosk-refused-punches")));
        Assert.Equal(2, Items(await Read("fore", "bulletins")).Count());
        Assert.Contains(Items(await Read("boss", "kiosk-refused-punches")), r => true);
    }

    [Theory]
    [InlineData("schedules/200", "schedules/999")]
    [InlineData("scheduleshifts/200", "scheduleshifts/999")]
    [InlineData("shiftevents/00000000-0000-0000-0000-000000000012", "shiftevents/00000000-0000-0000-0000-000000000099")]
    [InlineData("people/12", "people/999")]
    [InlineData("people/12/status", "people/999/status")]
    [InlineData("pto/balance/12", "pto/balance/999")]
    [InlineData("timeoff-requests/2", "timeoff-requests/999")]
    [InlineData("locations/2", "locations/999")]
    [InlineData("areas/12", "areas/999")]
    [InlineData("locations/2/daily-reports", "locations/999/daily-reports")]
    [InlineData("credentials/00000000-0000-0000-0000-000000000022", "credentials/00000000-0000-0000-0000-000000000099")]
    [InlineData("credentials/person/12", "credentials/person/999")]
    [InlineData("bulletins/00000000-0000-0000-0000-000000000032", "bulletins/00000000-0000-0000-0000-000000000099")]
    public async Task AnotherSitesIdAnswersLikeAMissingOne(string theirs, string missing)
    {
        var there = await Send(As("fore"), "GET", theirs);
        var nowhere = await Send(As("fore"), "GET", missing);

        Assert.Equal(HttpStatusCode.NotFound, there.StatusCode);
        // People and balances of a number nobody has used to answer as if they existed; a foreman learns nothing from either.
        Assert.True(nowhere.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.OK, $"{missing}: {nowhere.StatusCode}");
        Assert.True((await Send(As("boss"), "GET", theirs)).IsSuccessStatusCode, $"boss {theirs}");
    }

    [Fact]
    public async Task HisOwnSitesAnswerAsBefore()
    {
        foreach (var path in new[]
        {
            "schedules/100", "schedules/300", "scheduleshifts/100", $"shiftevents/{AnaPunch}", "people/11", "people/10", "pto/balance/11",
            "timeoff-requests/1", "locations/1", "locations/3", "areas/11", "locations/1/daily-reports", $"timesheet-days/11/{Yesterday}",
            $"timesheet-days/10/{Yesterday}", "shift-planning", "seat-rules", "attendance/now", "locations/active-status",
            "scheduleshiftsummaries/overtime-outlook", "scheduleshiftsummaries/pay-periods", "users/me/claims", "users/me/sites",
        })
            await Read("fore", path);
    }

    private static object Shift(int id, int person, int site, int day = 3, string status = "published") => new
    {
        scheduleId = id, name = "Shift", companyId = C, personId = person, locationId = site, areaId = 0, description = "changed",
        startDate = Today.AddDays(day).AddHours(7), endDate = Today.AddDays(day).AddHours(15), status,
    };

    private static object Punch(Guid id, int person, int site) => new
    {
        eventLogId = id, companyId = C, personId = person, locationId = site, eventType = "clockin", eventDate = DateTime.UtcNow,
    };

    private static object Draft(int person, int site, int? schedule = null) => new
    {
        shifts = new[] { new { scheduleId = schedule, personId = person, locationId = site, start = Today.AddDays(5).AddHours(7), end = Today.AddDays(5).AddHours(15) } },
    };

    private static object Wanted(int site) => new { personId = 0, locationId = site, start = Today.AddDays(5).AddHours(7), end = Today.AddDays(5).AddHours(15) };

    private string Everything() => Db(db => JsonSerializer.Serialize(new object[]
    {
        db.Schedules.AsNoTracking().OrderBy(s => s.ScheduleId).Select(s => new { s.ScheduleId, s.PersonId, s.LocationId, s.StartDate, s.EndDate, s.Status, s.Description }).ToList(),
        db.ScheduleShifts.AsNoTracking().OrderBy(s => s.ScheduleShiftId).Select(s => new { s.ScheduleShiftId, s.PersonId, s.LocationId, s.Status, s.Notes }).ToList(),
        db.ShiftEvents.AsNoTracking().OrderBy(e => e.EventLogId).Select(e => new { e.EventLogId, e.PersonId, e.LocationId, e.EventDate, e.GeofenceReviewedAt }).ToList(),
        db.TimeOffRequests.AsNoTracking().OrderBy(t => t.TimeOffRequestId).Select(t => new { t.TimeOffRequestId, t.Status }).ToList(),
        db.ReplacementRequests.AsNoTracking().Count(), db.ShiftSummaryApprovals.AsNoTracking().Count(),
        db.KioskRefusedPunches.AsNoTracking().Select(p => new { p.ReviewedAt, p.AcceptedAt }).ToList(),
        db.Locations.AsNoTracking().OrderBy(l => l.LocationId).Select(l => new { l.LocationId, l.NfcTagKey, l.Settings }).ToList(),
    }));

    [Fact]
    public async Task NothingIsWrittenAtAnotherSiteOrForItsPeople()
    {
        var fore = As("fore");
        var before = Everything();
        var writes = new (string Method, string Path, object? Body)[]
        {
            ("PUT", "schedules/200", Shift(BoShift, Bo, Theirs)),
            ("PUT", "schedules/200", Shift(BoShift, Ana, Mine)),
            ("PUT", "schedules/100", Shift(AnaShift, Ana, Theirs)),
            ("PUT", "schedules/100", Shift(AnaShift, Bo, Mine)),
            ("PUT", "schedules/300", Shift(OwnShift, Fore, Away, 4)),
            ("POST", "schedules", Shift(0, Ana, Theirs, 6)),
            ("POST", "schedules", Shift(0, Bo, Mine, 6)),
            ("DELETE", "schedules/200", null),
            ("POST", "schedules/200/void", null),
            ("DELETE", "scheduleshifts/200", null),
            ("POST", "shift-checks", Draft(Ana, Theirs)),
            ("POST", "shift-checks", Draft(Ana, Mine, BoShift)),
            ("POST", "shift-checks/candidates", Wanted(Theirs)),
            ("PUT", "seat-rules/2", new { fixedSeats = true }),
            ("POST", "shiftevents", Punch(Guid.NewGuid(), Bo, Theirs)),
            ("POST", "shiftevents", Punch(Guid.NewGuid(), Ana, Theirs)),
            ("PUT", $"shiftevents/{BoPunch}", Punch(BoPunch, Bo, Mine)),
            ("PATCH", $"shiftevents/{BoPunch}/review-geofence", null),
            ("DELETE", $"shiftevents/{BoPunch}", null),
            ("PUT", $"timesheet-days/12/{Yesterday}", new { version = "x", reason = "r", shifts = Array.Empty<object>() }),
            ("PUT", "shiftsummaryapprovals", new { personId = Bo, day = Today.AddDays(-1), status = "approved" }),
            ("PATCH", "timeoff-requests/2/approve", new { approved = true }),
            ("DELETE", "timeoff-requests/2", null),
            ("POST", "timeoff-requests", new { personId = Bo, type = "PTO", startDate = Today.AddDays(40), endDate = Today.AddDays(40) }),
            ("POST", "replacement-requests", new { shiftId = BoShift }),
            ("POST", "locations/2/nfc-tag", null),
            ("POST", "locations/2/nfc-tag/regenerate", null),
            ("POST", "kiosk-refused-punches/2/accept", new { reason = "r" }),
            ("POST", "kiosk-refused-punches/2/reviewed", null),
        };

        foreach (var (method, path, body) in writes)
        {
            var response = await Send(fore, method, path, body);
            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
                $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        Assert.Equal(before, Everything());
    }

    [Fact]
    public async Task HeWorksAtHisOwnSiteAsBefore()
    {
        await Read("fore", "schedules/100", "PUT", Shift(AnaShift, Ana, Mine));
        await Read("fore", "schedules", "POST", Shift(0, Ana, Mine, 6));
        await Read("fore", "shift-checks", "POST", Draft(Ana, Mine));
        await Read("fore", "shift-checks/candidates", "POST", Wanted(Mine));
        await Read("fore", "locations/1/nfc-tag", "POST", null);
        Assert.Equal("changed", Db(db => db.Schedules.Single(s => s.ScheduleId == AnaShift).Description));
    }

    [Fact]
    public async Task HisOwnPunchIsTakenAtAnySite()
    {
        var response = await Send(As("fore"), "POST", "shiftevents", Punch(Guid.NewGuid(), Fore, Theirs));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("GET", "users")]
    [InlineData("GET", "roles")]
    [InlineData("GET", "analytics/kpis")]
    [InlineData("GET", "audit-history/summary")]
    [InlineData("GET", "site-access")]
    [InlineData("PUT", "site-access/fore-uid")]
    [InlineData("PUT", "users/fore-uid/roles")]
    [InlineData("POST", "locations")]
    [InlineData("DELETE", "people/11")]
    public async Task WhatReachesTheWholeCompanyIsClosedToHim(string method, string path)
    {
        var response = await Send(As("fore"), method, path, method == "GET" ? null : new { });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("site_limited", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task WithNoSitesHeSeesHisOwnAndIsToldWhoCanFixIt()
    {
        await Read("boss", "site-access/fore-uid", "PUT", new { siteIds = Array.Empty<int>() });

        Assert.Equal(new[] { OwnShift }, await Numbers("fore", "schedules/search", "scheduleId"));
        Assert.Equal(new[] { Fore }, await Numbers("fore", "people", "personId"));
        Assert.Empty(Items(await Read("fore", "timeoff-requests")));
        var me = await Read("fore", "users/me/sites");
        Assert.True(me.GetProperty("limited").GetBoolean());
        Assert.Empty(me.GetProperty("siteIds").EnumerateArray());
        Assert.Equal("boss", Assert.Single(me.GetProperty("askNames").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task TheOfficeAssignsSites()
    {
        var unknown = await Send(As("boss"), "PUT", "site-access/fore-uid", new { siteIds = new[] { 999 } });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(As("boss"), "PUT", "site-access/nobody", new { siteIds = new[] { Mine } })).StatusCode);

        await Read("boss", "site-access/fore-uid", "PUT", new { siteIds = new[] { Theirs } });

        Assert.Equal(new[] { BoShift, OwnShift }, await Numbers("fore", "schedules/search", "scheduleId"));
        var rows = Items(await Read("boss", "site-access")).ToDictionary(r => r.GetProperty("uid").GetString()!);
        Assert.True(rows["fore-uid"].GetProperty("limited").GetBoolean());
        Assert.False(rows["boss-uid"].GetProperty("limited").GetBoolean());
        Assert.Equal(Theirs, Assert.Single(rows["fore-uid"].GetProperty("siteIds").EnumerateArray()).GetInt32());
        // Proposed from where he has shifts and punches; the person decides.
        Assert.Contains(rows["fore-uid"].GetProperty("suggestedSiteIds").EnumerateArray(), id => id.GetInt32() == Away);
    }

    [Fact]
    public async Task TheProjectManagerApprovesAReportTheForemanNeverSent()
    {
        await Read("boss", $"locations/1/daily-reports/{MineReport}/approve", "POST");

        Assert.Equal("Approved", Db(db => db.LocationDailyReports.Single(r => r.ReportId == MineReport).Status));
        Assert.Equal(HttpStatusCode.NotFound, (await Send(As("fore"), "POST", $"locations/2/daily-reports/{TheirReport}/approve")).StatusCode);
    }

    private const int Cleaner = 14;

    [Fact]
    public async Task AnEmployeeWithNoSitesKeepsEverythingThatIsTheirOwn()
    {
        var talk = Guid.NewGuid();
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
            db.Persons.Add(new Person { PersonId = Cleaner, CompanyId = C, Name = "kim", Email = "kim@example.test", Status = "Active" });
            var start = Today.AddDays(4).AddHours(7);
            db.Schedules.Add(new Schedule { ScheduleId = 400, CompanyId = C, Name = "Shift", PersonId = Cleaner.ToString(), LocationId = Away, StartDate = start, EndDate = start.AddHours(8), Status = "published" });
            db.ScheduleShifts.Add(new ScheduleShift { ScheduleShiftId = 400, ScheduleId = 400, CompanyId = C, PersonId = Cleaner, LocationId = Away, AreaId = 0, StartDate = start, EndDate = start.AddHours(8), Status = "published", Notes = "" });
            db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = C, PersonId = Cleaner, LocationId = Away, EventType = "clockin", EventDate = Today.AddDays(-1).AddHours(7) });
            db.SafetyContents.Add(new SafetyContent { SafetyContentId = talk, CompanyId = C, LocationId = Away, Title = "Ladders", Description = "d", CreatedByPersonId = Boss, Status = "Published" });
            db.ReplacementRequests.Add(new ReplacementRequest { RequestId = 1, CompanyId = C, ShiftId = BoShift, Status = "Open", CreatedAt = Today });
            db.SaveChanges();
            var keys = new[] { "shift-events.create", "shift-events.read", "schedules.read", "schedule-shift-summaries.read", "documents.read",
                "safety.read", "bulletins.read", "timeoff-requests.create", "timeoff-requests.read", "pto.read", "people.read", "replacement-requests.read", "replacement-requests.update" };
            Member(db, "kim", "Cleaning", db.Permissions.Where(p => keys.Contains(p.Key)).ToList());
            db.SaveChanges();
        }

        var punch = await Send(As("kim"), "POST", "shiftevents", Punch(Guid.NewGuid(), Cleaner, Theirs));
        Assert.Equal(HttpStatusCode.Created, punch.StatusCode);
        var other = await Send(As("kim"), "POST", "shiftevents", Punch(Guid.NewGuid(), Bo, Theirs));
        Assert.Contains("other_person", await other.Content.ReadAsStringAsync());
        foreach (var (path, body) in new (string, object)[]
        {
            ("phone-punch", new { }), ("nfc-punch", new { }), ($"/api/kiosk/{C}/clock", new { personId = Cleaner, eventType = "ClockIn", eventLogId = Guid.NewGuid() }),
        })
        {
            var answer = await (await Send(As("kim"), "POST", path, body)).Content.ReadAsStringAsync();
            Assert.DoesNotContain("site_limited", answer);
        }

        Assert.Equal(new[] { 400 }, await Numbers("kim", "schedules/search", "scheduleId"));
        Assert.Equal(new[] { Cleaner }, await Numbers("kim", "shiftevents", "personId"));
        Assert.Equal(new[] { Cleaner }, await Numbers("kim", $"scheduleshiftsummaries?{Range}", "personId"));
        await Read("kim", $"timesheet-days/{Cleaner}/{Yesterday}");
        await Read("kim", "documents");
        Assert.Contains(Items(await Read("kim", "safety/pending")), s => s.GetProperty("safetyContentId").GetGuid() == talk);
        await Read("kim", $"safety/{talk}");
        Assert.True((await Send(As("kim"), "POST", $"safety/{talk}/acknowledge", new { notes = "" })).IsSuccessStatusCode);
        await Read("kim", $"people/{Cleaner}");
        await Read("kim", $"pto/balance/{Cleaner}");
        Assert.Equal(HttpStatusCode.Created, (await Send(As("kim"), "POST", "timeoff-requests", new { personId = Cleaner, type = "PTO", startDate = Today.AddDays(50), endDate = Today.AddDays(50) })).StatusCode);
        await Read("kim", "replacement-requests/1");
        var taken = await Send(As("kim"), "POST", "replacement-requests/1/accept", new { personId = Cleaner, acceptWarnings = true });
        Assert.DoesNotContain("site_limited", await taken.Content.ReadAsStringAsync());
        Assert.NotEqual(HttpStatusCode.NotFound, taken.StatusCode);
    }

    [Fact]
    public async Task TheAdminRoleIsNeverLimited_EvenWithTheBoxUnticked()
    {
        using (var scope = _api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
            Member(db, "ada", RoleSeedService.AdminRoleName, db.Permissions.Where(p => p.Key != "locations.all").ToList());
            db.SaveChanges();
        }

        await Read("ada", "schedules/200");
        await Read("ada", "site-access");
    }

    [Fact]
    public async Task WhoeverCreatesACompanyFromThePhone_IsNotLimited()
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        var account = Guid.NewGuid();
        var registration = new CompanyRegistrationService(db, new Mock<ISandboxService>().Object, new RoleSeedService(db));

        var (company, owner) = await registration.CreateAsync(
            new NewCompany("New Roofing", "new@example.test", null, "UTC", OwnerIsEmployee: true),
            new NewOwner("new-uid", "new@example.test", "Nora", EmailVerified: true, AccountId: account));
        var session = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, owner.Uid) }, "test"));
        var seen = await scope.ServiceProvider.GetRequiredService<ISiteAccessService>().ScopeAsync(company.CompanyId, session);

        Assert.False(seen.Limited);
        Assert.Contains(db.Persons, p => p.CompanyId == company.CompanyId && p.AccountId == account);
    }

    [Fact]
    public void EveryRuleIsForARouteThatExists()
    {
        var actions = typeof(SiteScopeRules).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Controller") && typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods().Select(m => $"{t.Name[..^"Controller".Length]}.{m.Name}"))
            .ToHashSet();

        Assert.Empty(SiteScopeRules.All.Keys.Where(k => !actions.Contains(k)));
    }

    [Fact]
    public async Task APageHoldsOnlyWhatHeMaySee_AndSoDoesItsTotal()
    {
        var page = await Read("fore", "schedules/paged?pageSize=1&page=2");

        Assert.Equal(2, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(OwnShift, Assert.Single(Items(page)).GetProperty("scheduleId").GetInt32());
    }

    [Fact]
    public async Task EveryRoleThatExistedKeepsAllSitesOnce_AndARemovalStays()
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        // As on the day of the update: the permission does not exist yet.
        var all = db.Permissions.Single(p => p.Key == "locations.all");
        db.RolePermissions.RemoveRange(db.RolePermissions.Where(r => r.PermissionId == all.PermissionId));
        db.Permissions.Remove(all);
        await db.SaveChangesAsync();
        int Holders() => db.RolePermissions.AsNoTracking().Count(r => r.Permission.Key == "locations.all");

        await new PermissionSeedService(db).SeedAsync();
        Assert.Equal(2, Holders());

        var foreman = db.Roles.Single(r => r.Name == "Foreman");
        db.RolePermissions.Remove(db.RolePermissions.Single(r => r.RoleId == foreman.RoleId && r.Permission.Key == "locations.all"));
        await db.SaveChangesAsync();
        await new PermissionSeedService(db).SeedAsync();
        await new RoleSeedService(db).SeedAsync();

        Assert.False(db.RolePermissions.AsNoTracking().Any(r => r.RoleId == foreman.RoleId && r.Permission.Key == "locations.all"));
        Assert.True(db.RolePermissions.AsNoTracking().Any(r => r.Role.Name == "Admin" && r.Permission.Key == "locations.all"));
    }
}
