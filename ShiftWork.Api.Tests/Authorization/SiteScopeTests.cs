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

    [Fact]
    public async Task ThePayrollExportKeepsToHisSites_AndOnesOwnHoursAreAlwaysHis()
    {
        var range = $"from={Today.AddDays(-7):yyyy-MM-dd}&to={Today:yyyy-MM-dd}";

        var file = await Read("fore", $"payroll-export?{range}&shape=day");
        Assert.True(file.GetProperty("partial").GetBoolean());
        Assert.DoesNotContain(file.GetProperty("leftOut").EnumerateArray(), d => d.GetProperty("personId").GetInt32() == Bo);
        Assert.Contains(file.GetProperty("leftOut").EnumerateArray(), d => d.GetProperty("personId").GetInt32() == Ana);
        var all = await Read("boss", $"payroll-export?{range}&shape=day");
        Assert.Contains(all.GetProperty("leftOut").EnumerateArray(), d => d.GetProperty("personId").GetInt32() == Bo);

        var totals = await Read("fore", $"payroll-export?{range}&shape=totals");
        var csv = await Send(As("fore"), "GET",
            $"payroll-export/file?{range}&shape=totals&fingerprint={totals.GetProperty("fingerprint").GetString()}");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        Assert.Contains("loqzen-payroll-scope-a-", csv.Content.Headers.ContentDisposition!.ToString());

        await Read("fore", "my-hours");
        // Somebody with no permission at all still reads their own.
        Change(db => db.UserRoles.RemoveRange(db.UserRoles.Where(u => u.CompanyUserId == "cu-fore")));
        await Read("fore", "my-hours");
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(As("fore"), "GET", $"payroll-export?{range}&shape=day")).StatusCode);
    }

    [Theory]
    [InlineData("payroll-export?from=2027-01-05&to=2027-01-04&shape=day")]
    [InlineData("payroll-export?from=2027-01-01&to=2027-12-31&shape=day")]
    [InlineData("payroll-export?from=2027-01-01&shape=day")]
    [InlineData("payroll-export?from=2027-01-01&to=2027-01-02&shape=money")]
    public async Task APayrollExportThatMakesNoSense_IsRefused(string path) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(As("boss"), "GET", path)).StatusCode);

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
            ("POST", "timeoff-requests/2/undo", new { reason = "r" }),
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
    private const int Cy = 15;
    private const string TabletKey = "tablet-key-for-tests";

    private void Change(Action<ShiftWorkContext> change)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        change(db);
        db.SaveChanges();
    }

    private HttpClient Tablet(string who)
    {
        Change(db => db.KioskDevices.Add(new KioskDevice
        {
            CompanyId = C, Name = "Door", ActivatedAt = Today, CreatedAt = Today,
            KeyHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(TabletKey))),
        }));
        var client = As(who);
        client.DefaultRequestHeaders.Add(KioskKeyFilter.Header, TabletKey);
        return client;
    }

    private static object Clock(int person, int site) => new { personId = person, locationId = site, eventType = "ClockIn", eventLogId = Guid.NewGuid() };

    private static string Kiosk(string rest) => $"/api/kiosk/{C}/{rest}";

    [Theory]
    [InlineData(Bo, Theirs)]
    [InlineData(Bo, Mine)]
    [InlineData(Ana, Theirs)]
    public async Task OnTheTabletRoutes_WithoutATabletKey_HeClocksOnlyWhereHeMayPunch(int person, int site)
    {
        var before = Db(db => db.ShiftEvents.Count() + db.KioskRefusedPunches.Count());

        var response = await Send(As("fore"), "POST", Kiosk("clock"), Clock(person, site));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, Db(db => db.ShiftEvents.Count() + db.KioskRefusedPunches.Count()));
    }

    [Theory]
    [InlineData(Fore, Theirs)]
    [InlineData(Ana, Mine)]
    public async Task OnTheTabletRoutes_HisOwnClockAndHisSiteAnswerAsBefore(int person, int site)
    {
        var response = await Send(As("fore"), "POST", Kiosk("clock"), Clock(person, site));

        Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("site_limited", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OnTheTabletRoutes_WithoutATabletKey_ListsHoldWhatIsHis()
    {
        Assert.Equal(new[] { Fore, Ana }, await Numbers("fore", Kiosk("employees"), "personId"));
        Assert.Equal(new[] { Mine, Away }, await Numbers("fore", Kiosk("locations"), "locationId"));
        Assert.Equal(4, (await Numbers("boss", Kiosk("employees"), "personId")).Length);
    }

    [Theory]
    [InlineData("GET", "post-clockout?personId=12")]
    [InlineData("POST", "bulletins/00000000-0000-0000-0000-000000000032/mark-read?personId=12")]
    [InlineData("POST", "safety/00000000-0000-0000-0000-000000000042/acknowledge?personId=12")]
    public async Task OnTheTabletRoutes_WithoutATabletKey_NothingAboutSomebodyElsewhere(string method, string path)
    {
        Change(db => db.SafetyContents.Add(new SafetyContent { SafetyContentId = new Guid("00000000-0000-0000-0000-000000000042"), CompanyId = C, Title = "Ladders", Description = "d", CreatedByPersonId = Boss, Status = "Published" }));

        var response = await Send(As("fore"), method, Kiosk(path));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, Db(db => db.BulletinReads.Count() + db.SafetyAcknowledgments.Count()));
    }

    [Fact]
    public async Task WithATabletKey_TheTabletRoutesAnswerAsBefore()
    {
        var tablet = Tablet("fore");

        var employees = JsonDocument.Parse(await (await Send(tablet, "GET", Kiosk("employees"))).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(4, employees.GetArrayLength());
        Assert.NotEqual(HttpStatusCode.NotFound, (await Send(tablet, "POST", Kiosk("clock"), Clock(Bo, Theirs))).StatusCode);
    }

    [Fact]
    public async Task HeAnswersClockOutQuestionsOnlyForPunchesHeMayTouch()
    {
        static object[] For(Guid punch) => new object[] { new { shiftEventId = punch, kioskQuestionId = 999, answerText = "yes" } };

        Assert.Equal(HttpStatusCode.NotFound, (await Send(As("fore"), "POST", "/api/kiosk/answers", For(BoPunch))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(As("fore"), "POST", "/api/kiosk/answers", For(AnaPunch))).StatusCode);
        Assert.Equal(AnaPunch, Assert.Single(Db(db => db.KioskAnswers.ToList())).ShiftEventId);
    }

    private bool Holds(string role) => Db(db => db.RolePermissions.Any(r => r.Role.Name == role && r.Permission.Key == "locations.all"));

    private int RoleId(string name) => Db(db => db.Roles.Single(r => r.CompanyId == C && r.Name == name).RoleId);

    private string[] AllKeysButSites() => Db(db => db.Permissions.Where(p => p.Key != "locations.all").Select(p => p.Key).ToArray());

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task APageThatDoesNotKnowAboutSites_DoesNotTakeThemFromARole(bool knows, bool stillHolds)
    {
        var (id, keys) = (RoleId("Office"), AllKeysButSites());

        await Read("boss", $"roles/{id}/permissions", "PUT", new { roleId = id, permissionKeys = keys, knowsAllSites = knows });
        Assert.Equal(stillHolds, Holds("Office"));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task SavingARoleFollowsTheSameRule(bool knows, bool stillHolds)
    {
        var (id, keys) = (RoleId("Office"), AllKeysButSites());

        await Read("boss", $"roles/{id}", "PUT", new { roleId = id, name = "Office", description = "d", companyId = C, permissions = keys, knowsAllSites = knows });
        Assert.Equal(stillHolds, Holds("Office"));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ARoleIsCreatedWithItsPermissionsInOneRequest(bool knows, bool holds)
    {
        var made = await Read("boss", "roles", "POST", new { name = "Lead", description = "d", companyId = C, permissions = new[] { "schedules.read" }, knowsAllSites = knows });

        var keys = Db(db => db.RolePermissions.Where(r => r.RoleId == made.GetProperty("roleId").GetInt32()).Select(r => r.Permission.Key).ToList());
        Assert.Contains("schedules.read", keys);
        Assert.Equal(holds, keys.Contains("locations.all"));
    }

    [Fact]
    public async Task TakingAccessAway_ActsOnTheNextRequest()
    {
        await Read("fore", "schedules/100");
        await Read("boss", "schedules/200");

        await Read("boss", "site-access/fore-uid", "PUT", new { siteIds = Array.Empty<int>() });
        Assert.Equal(HttpStatusCode.NotFound, (await Send(As("fore"), "GET", "schedules/100")).StatusCode);

        Change(db => db.RolePermissions.Remove(db.RolePermissions.Single(r => r.Role.Name == "Office" && r.Permission.Key == "locations.all")));
        Assert.Equal(HttpStatusCode.NotFound, (await Send(As("boss"), "GET", "schedules/200")).StatusCode);
    }

    [Theory]
    [InlineData("schedules")]
    [InlineData("schedules/search")]
    [InlineData("locations")]
    public async Task WithNoSitesAndNothingOfHisOwn_ListsAreEmptyNotMissing(string path)
    {
        Change(db =>
        {
            db.UserLocationScopes.RemoveRange(db.UserLocationScopes);
            db.ScheduleShifts.RemoveRange(db.ScheduleShifts.Where(s => s.PersonId == Fore));
            db.Schedules.RemoveRange(db.Schedules.Where(s => s.ScheduleId == OwnShift));
        });

        Assert.Empty(Items(await Read("fore", path)));
    }

    [Fact]
    public async Task SitesAreSuggestedForAnEmployeeLinkedByProfile()
    {
        Change(db =>
        {
            var person = db.Persons.Single(p => p.PersonId == Fore);
            person.Email = "another-address@example.test";
            db.CompanyUserProfiles.Add(new CompanyUserProfile { CompanyUserId = "cu-fore", CompanyId = C, PersonId = Fore, RoleId = db.Roles.Single(r => r.Name == "Foreman").RoleId });
        });

        var fore = Items(await Read("boss", "site-access")).Single(r => r.GetProperty("uid").GetString() == "fore-uid");

        Assert.Contains(fore.GetProperty("suggestedSiteIds").EnumerateArray(), id => id.GetInt32() == Away);
    }

    /// <summary>Cy punched at Mine yesterday and works at Theirs next: seen, but not one of his now.</summary>
    private void Passing() => Change(db =>
    {
        db.Persons.Add(new Person { PersonId = Cy, CompanyId = C, Name = "cy", Email = "cy@example.test", Status = "Active" });
        db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = C, PersonId = Cy, LocationId = Mine, EventType = "clockin", EventDate = Today.AddDays(-1).AddHours(7) });
        var start = Today.AddDays(2).AddHours(7);
        db.Schedules.Add(new Schedule { ScheduleId = 500, CompanyId = C, Name = "Shift", PersonId = Cy.ToString(), LocationId = Theirs, StartDate = start, EndDate = start.AddHours(8), Status = "published" });
        db.Credentials.Add(new Credential { CredentialId = Guid.NewGuid(), CompanyId = C, PersonId = Cy, Name = "OSHA", ExpiryDate = Today.AddDays(10), DocumentUrl = "cy.pdf" });
        db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 5, CompanyId = C, PersonId = Cy, Type = "PTO", Status = "Pending", Reason = "medical", StartDate = Today.AddDays(30), EndDate = Today.AddDays(30) });
    });

    [Fact]
    public async Task OfSomebodyWhoOnlyPassedThrough_HeSeesNoFilesBalanceOrReasons()
    {
        Passing();

        var file = Items(await Read("fore", "credentials")).Single(c => c.GetProperty("personId").GetInt32() == Cy);
        Assert.False(file.GetProperty("hasDocument").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(As("fore"), "GET", $"pto/balance/{Cy}")).StatusCode);
        var off = await Read("fore", "timeoff-requests/5");
        Assert.True(!off.TryGetProperty("reason", out var reason) || reason.ValueKind == JsonValueKind.Null);
        await Read("fore", $"pto/balance/{Ana}");
    }

    [Fact]
    public async Task ADayAtTwoSitesSaysItNeedsBoth_AndHisOwnIsNotHisToApprove()
    {
        Change(db =>
        {
            foreach (var (person, site) in new[] { (Ana, Theirs), (Fore, Theirs) })
                db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = C, PersonId = person, LocationId = site, EventType = "clockin", EventDate = Today.AddDays(-1).AddHours(12) });
            db.RolePermissions.Remove(db.RolePermissions.Single(r => r.Role.Name == "Office" && r.Permission.Key == "shift-summary-approvals.update"));
        });

        var rows = Items(await Read("fore", $"scheduleshiftsummaries?{Range}")).ToList();

        var ana = rows.Where(r => r.GetProperty("personId").GetInt32() == Ana && r.GetProperty("day").GetString()!.StartsWith(Yesterday)).ToList();
        Assert.NotEmpty(ana);
        Assert.All(ana, r => Assert.True(r.GetProperty("needsBothSites").GetBoolean()));
        var own = rows.Where(r => r.GetProperty("personId").GetInt32() == Fore && r.GetProperty("day").GetString()!.StartsWith(Yesterday)).ToList();
        Assert.NotEmpty(own);
        Assert.All(own, r => Assert.Equal("another", r.GetProperty("ownApproval").GetString()));
    }

    [Fact]
    public void EveryRuleThatChangesAnAnswerExpectsWhatItsActionAnswers()
    {
        var controllers = typeof(SiteScopeRules).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Controller") && typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t))
            .ToDictionary(t => t.Name[..^"Controller".Length]);
        // These say what they answer only in code; their lists are covered by the tests above.
        var untyped = new[] { "ScheduleShiftSummaries.Get", "ScheduleShiftSummaries.GetOvertimeOutlook" };

        Assert.Empty(SiteScopeRules.Answers.Keys.Except(SiteScopeRules.All.Keys));
        var wrong = new List<string>();
        foreach (var (key, expected) in SiteScopeRules.Answers.Where(a => !untyped.Contains(a.Key)))
        {
            var (controller, action) = (key.Split('.')[0], key.Split('.')[1]);
            var answer = controllers[controller].GetMethods().First(m => m.Name == action).ReturnType;
            while (answer.IsGenericType && (answer.GetGenericTypeDefinition() == typeof(Task<>)
                || answer.GetGenericTypeDefinition() == typeof(Microsoft.AspNetCore.Mvc.ActionResult<>)))
                answer = answer.GetGenericArguments()[0];
            if (!expected.IsAssignableFrom(answer)) wrong.Add($"{key}: expects {expected}, the action says {answer}");
        }
        Assert.Empty(wrong);
    }
}
