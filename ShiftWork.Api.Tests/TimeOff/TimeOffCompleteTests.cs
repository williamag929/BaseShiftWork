using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.TimeOff;

/// <summary>Cancelling one's own request, undoing an approved one, and what a manager is told before deciding.</summary>
public sealed class TimeOffCompleteTests : IDisposable
{
    private const string C = "off-a";
    private const int Ana = 11, Bea = 12, Boss = 13, Dan = 14, Rita = 15, Fore = 16, Mine = 1, Theirs = 2;
    private static readonly DateTime Today = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
    private static readonly DateTime Soon = Today.AddDays(30);

    private readonly ApiPipeline _api = new();

    public TimeOffCompleteTests()
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        db.Companies.Add(new Company { CompanyId = C, Name = C, Address = "", PhoneNumber = "", Email = "a@example.test", TimeZone = "UTC" });
        db.CompanySettings.Add(new CompanySettings { CompanyId = C, DefaultTimeZone = "UTC" });
        foreach (var (id, name) in new[] { (Mine, "Mine"), (Theirs, "Theirs") })
            db.Locations.Add(new Location { LocationId = id, CompanyId = C, Name = name, Address = "1 Main", City = "", State = "", Country = "US", ZipCode = "0", GeoCoordinates = "", RatioMax = 100, Status = "Active", TimeZone = "UTC" });
        foreach (var (id, name) in new[] { (Ana, "ana"), (Bea, "bea"), (Boss, "boss"), (Dan, "dan"), (Rita, "rita"), (Fore, "fore") })
            db.Persons.Add(new Person { PersonId = id, CompanyId = C, Name = name, Email = $"{name}@example.test", Status = "Active", PtoStartingBalance = 40 });
        db.SaveChanges();

        new PermissionSeedService(db).SeedAsync().GetAwaiter().GetResult();
        var all = db.Permissions.ToList();
        IEnumerable<Permission> Only(params string[] keys) => all.Where(p => keys.Contains(p.Key));
        Member(db, "ana", "Employee", Only("timeoff-requests.read", "timeoff-requests.create", "locations.all"));
        Member(db, "dan", "Deleter", Only("timeoff-requests.read", "timeoff-requests.delete", "locations.all"));
        Member(db, "rita", "Reader", Only("timeoff-requests.read", "pto.read", "locations.all"));
        Member(db, "boss", "Office", all);
        // A web account with nobody behind it in the list of people.
        Member(db, "ghost", "Watcher", Only("timeoff-requests.read", "timeoff-requests.create", "locations.all"));
        Member(db, "fore", "Foreman", all.Where(p => p.Key != "locations.all"));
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
        foreach (var permission in permissions.ToList()) db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        db.UserRoles.Add(new UserRole { CompanyUserId = $"cu-{name}", CompanyId = C, RoleId = role.RoleId });
    }

    private HttpClient As(string name)
    {
        var client = _api.CreateClient();
        var id = name switch { "ana" => Ana, "dan" => Dan, "rita" => Rita, "fore" => Fore, "ghost" => 999, _ => Boss };
        var token = ApiToken.Create(new Person { PersonId = id, CompanyId = C, Email = $"{name}@example.test" }, $"{name}-uid",
            _api.Services.GetRequiredService<SigningKeys>().Current, 1);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private Task<HttpResponseMessage> Send(string who, HttpMethod method, string path, object? body = null, string company = C)
    {
        var request = new HttpRequestMessage(method, $"/api/companies/{company}/{path}");
        if (body != null) request.Content = JsonContent.Create(body);
        return As(who).SendAsync(request);
    }

    private Task<HttpResponseMessage> Cancel(string who, int id) => Send(who, HttpMethod.Delete, $"timeoff-requests/{id}");
    private Task<HttpResponseMessage> Approve(int id) => Send("boss", HttpMethod.Patch, $"timeoff-requests/{id}/approve", new { approved = true });
    private Task<HttpResponseMessage> Undo(string who, int id, string? reason = null) => Send(who, HttpMethod.Post, $"timeoff-requests/{id}/undo", new { reason });

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    private T Db<T>(Func<ShiftWorkContext, T> read)
    {
        using var scope = _api.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<ShiftWorkContext>());
    }

    private void Save(Action<ShiftWorkContext> write) => Db(db => { write(db); db.SaveChanges(); return 0; });

    private void Request(int id, int person, string status = "Pending", string type = "PTO", DateTime? day = null) => Save(db => db.TimeOffRequests.Add(new TimeOffRequest
    {
        TimeOffRequestId = id, CompanyId = C, PersonId = person, Type = type, Status = status, HoursRequested = 8,
        StartDate = day ?? Weekday, EndDate = day ?? Weekday,
    }));

    /// <summary>A working day, so that the request takes hours.</summary>
    private static DateTime Weekday => Soon.DayOfWeek switch { DayOfWeek.Saturday => Soon.AddDays(2), DayOfWeek.Sunday => Soon.AddDays(1), _ => Soon };

    private string StatusOf(int id) => Db(db => db.TimeOffRequests.Single(t => t.TimeOffRequestId == id).Status);
    private decimal[] Ledger(int person) => Db(db => db.PTOLedgers.Where(l => l.PersonId == person).OrderBy(l => l.EntryDate).Select(l => l.HoursChange).ToArray());
    private decimal Balance(int person) => Db(db => db.PTOLedgers.Where(l => l.PersonId == person).OrderBy(l => l.EntryDate).Select(l => l.BalanceAfter).LastOrDefault());

    [Fact]
    public async Task SomebodyCancelsTheirOwnPendingRequest_WithThePermissionThatLetThemAsk()
    {
        Request(1, Ana);

        Assert.Equal(HttpStatusCode.NoContent, (await Cancel("ana", 1)).StatusCode);
        Assert.Equal("Cancelled", StatusOf(1));
    }

    [Fact]
    public async Task SomebodyElsesRequest_TakesThePermissionToDecide()
    {
        Request(1, Ana);

        Assert.Equal(HttpStatusCode.Forbidden, (await Cancel("dan", 1)).StatusCode);
        Assert.Equal("Pending", StatusOf(1));
        Assert.Equal(HttpStatusCode.NoContent, (await Cancel("boss", 1)).StatusCode);
        Request(2, Dan);
        Assert.Equal(HttpStatusCode.NoContent, (await Cancel("dan", 2)).StatusCode);
    }

    [Theory]
    [InlineData("Approved")]
    [InlineData("Denied")]
    [InlineData("Cancelled")]
    public async Task OnlyAPendingRequestIsCancelled(string status)
    {
        Request(1, Ana, status);

        Assert.Equal(HttpStatusCode.Conflict, (await Cancel("boss", 1)).StatusCode);
        Assert.Equal(status, StatusOf(1));
    }

    [Fact]
    public async Task UndoingAnApproval_GivesTheHoursBackOnce()
    {
        Request(1, Ana);
        await Json(await Approve(1));
        Assert.Equal(32, Balance(Ana));

        await Json(await Undo("boss", 1, "Came to work"));
        var again = await Undo("boss", 1);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(new[] { -8m, 8m }, Ledger(Ana));
        Assert.Equal(40, Balance(Ana));
        var request = Db(db => db.TimeOffRequests.Single());
        Assert.Equal("Cancelled", request.Status);
        Assert.Contains("boss", request.ApprovalNotes);
        Assert.Contains("Came to work", request.ApprovalNotes);
        Assert.Empty(Db(db => db.ShiftEvents.Where(e => e.EventType == "timeoff").ToList()));
    }

    [Fact]
    public async Task UndoingTimeOffThatTookNoHours_ReturnsNone()
    {
        Request(1, Ana, type: "Unpaid");
        await Json(await Approve(1));

        await Json(await Undo("boss", 1));

        Assert.Empty(Ledger(Ana));
    }

    [Fact]
    public async Task UndoAfterANewMonth_KeepsTheAccrualAndTheHours()
    {
        var month = new DateTime(Today.Year, Today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var before = month.AddMonths(-1);
        Request(1, Ana, "Approved");
        Save(db =>
        {
            var ana = db.Persons.Single(p => p.PersonId == Ana);
            (ana.PtoAccrualRatePerMonth, ana.PtoStartDate, ana.PtoLastAccruedAt) = (4, before, before);
            db.PTOLedgers.Add(new PTOLedger { CompanyId = C, PersonId = Ana, EntryDate = before.AddDays(2), HoursChange = -8, BalanceAfter = 32, Reason = "TimeOff #1 (PTO)" });
            // Another request whose number starts the same is not this one's.
            db.PTOLedgers.Add(new PTOLedger { CompanyId = C, PersonId = Ana, EntryDate = before.AddDays(3), HoursChange = -2, BalanceAfter = 30, Reason = "TimeOff #12 (PTO)" });
        });

        await Json(await Undo("boss", 1));

        Assert.Equal(42, Balance(Ana));
    }

    [Fact]
    public async Task OnlyWhoMayDecide_UndoesAndOnlyInTheirCompanyAndSites()
    {
        Request(1, Ana, "Approved");

        Assert.Equal(HttpStatusCode.Forbidden, (await Undo("ana", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Undo("dan", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Undo("fore", 1)).StatusCode);
        Assert.Contains((await Send("boss", HttpMethod.Post, "timeoff-requests/1/undo", new { }, "off-b")).StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        Assert.Equal("Approved", StatusOf(1));
    }

    [Fact]
    public async Task AShiftAlreadyGivenAway_StaysAndTheManagerIsTold()
    {
        Request(1, Ana, "Approved");
        var start = Weekday.AddHours(7);
        Save(db =>
        {
            db.Schedules.Add(new Schedule { ScheduleId = 100, CompanyId = C, Name = "Shift", PersonId = Bea.ToString(), LocationId = Mine, StartDate = start, EndDate = start.AddHours(8), Status = "published" });
            db.AuditHistories.Add(new AuditHistory { Id = Guid.NewGuid(), CompanyId = C, EntityName = "Schedule", EntityId = "100", ActionType = "Updated", FieldName = "PersonId", OldValue = Ana.ToString(), NewValue = Bea.ToString(), ActionDate = DateTime.UtcNow, UserId = "boss-uid" });
        });

        var answer = await Json(await Undo("boss", 1));

        var given = Assert.Single(answer.GetProperty("givenAway").EnumerateArray().ToList());
        Assert.Equal("bea", given.GetProperty("personName").GetString());
        Assert.StartsWith(start.ToString("yyyy-MM-dd"), given.GetProperty("start").GetString());
        Assert.Equal(Bea.ToString(), Db(db => db.Schedules.Single().PersonId));
    }

    [Fact]
    public async Task WhoMayDecide_SeesTheBalanceOnThePendingList()
    {
        Request(1, Ana);

        var boss = await Json(await Send("boss", HttpMethod.Get, "timeoff-requests?status=Pending"));
        var rita = await Json(await Send("rita", HttpMethod.Get, "timeoff-requests?status=Pending"));

        Assert.Equal(40m, boss[0].GetProperty("ptoBalanceNow").GetDecimal());
        Assert.Equal(0, rita.GetArrayLength());
    }

    [Fact]
    public async Task WithoutThePermissionToDecide_OnlyTheirOwnRequestsAreSeen()
    {
        Request(1, Ana);
        Request(2, Bea);

        var mine = await Json(await Send("ana", HttpMethod.Get, "timeoff-requests"));
        var asked = await Json(await Send("ana", HttpMethod.Get, $"timeoff-requests?personId={Bea}"));
        var nobody = await Json(await Send("ghost", HttpMethod.Get, "timeoff-requests"));
        var all = await Json(await Send("boss", HttpMethod.Get, "timeoff-requests"));

        Assert.Equal(new[] { Ana }, mine.EnumerateArray().Select(r => r.GetProperty("personId").GetInt32()));
        Assert.Equal(0, asked.GetArrayLength());
        Assert.Equal(0, nobody.GetArrayLength());
        Assert.Equal(2, all.GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await Send("ana", HttpMethod.Get, "timeoff-requests/2")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send("ana", HttpMethod.Get, "timeoff-requests/1")).StatusCode);
    }

    [Fact]
    public async Task AskingForSomebodyElse_TakesThePermissionToDecide()
    {
        object For(int person) => new { personId = person, type = "PTO", startDate = Weekday, endDate = Weekday };

        Assert.Equal(HttpStatusCode.Forbidden, (await Send("ana", HttpMethod.Post, "timeoff-requests", For(Bea))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("ghost", HttpMethod.Post, "timeoff-requests", For(Bea))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Send("ana", HttpMethod.Post, "timeoff-requests", For(Ana))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Send("boss", HttpMethod.Post, "timeoff-requests", For(Bea))).StatusCode);
    }

    private static DateTime ThisMonth => new(Today.Year, Today.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Four hours a month, and this month's not written down yet.</summary>
    private void AnaAccrues() => Save(db =>
    {
        var ana = db.Persons.Single(p => p.PersonId == Ana);
        (ana.PtoAccrualRatePerMonth, ana.PtoStartDate, ana.PtoLastAccruedAt) = (4, ThisMonth.AddMonths(-1), ThisMonth.AddMonths(-1));
    });

    [Fact]
    public async Task ABalanceAskedForALaterDay_WritesNothingForTheFuture()
    {
        AnaAccrues();

        var answer = await Json(await Send("rita", HttpMethod.Get, $"pto/balance/{Ana}?asOf={Today.AddYears(1):yyyy-MM-dd}T00:00:00Z"));

        Assert.Equal(44m, answer.GetProperty("balance").GetDecimal());
        Assert.Equal(new[] { 4m }, Ledger(Ana));
    }

    [Fact]
    public async Task ReadingThePendingList_CountsTheAccrualWithoutWritingIt()
    {
        AnaAccrues();
        Request(1, Ana);

        var boss = await Json(await Send("boss", HttpMethod.Get, "timeoff-requests?status=Pending"));

        Assert.Equal(44m, boss[0].GetProperty("ptoBalanceNow").GetDecimal());
        Assert.Empty(Ledger(Ana));
    }

    [Fact]
    public async Task BalancesReadAtOnce_AddTheMonthOnce()
    {
        AnaAccrues();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Send("rita", HttpMethod.Get, $"pto/balance/{Ana}")));

        Assert.Equal(new[] { 4m }, Ledger(Ana));
    }

    [Fact]
    public async Task ApprovalsAtOnce_LoseNeither()
    {
        for (var id = 1; id <= 4; id++) Request(id, Ana, day: Weekday.AddDays(7 * id));

        await Task.WhenAll(Enumerable.Range(1, 4).Select(Approve));

        Assert.Equal(40 - 4 * 8, Balance(Ana));
    }

    [Fact]
    public async Task UndoingDaysAlreadyOver_HasToBeSaidTwice()
    {
        Request(1, Ana, "Approved", day: Today.AddDays(-7));

        var unsaid = await Undo("boss", 1);

        Assert.Equal(HttpStatusCode.Conflict, unsaid.StatusCode);
        Assert.Contains("days_over", await unsaid.Content.ReadAsStringAsync());
        Assert.Equal("Approved", StatusOf(1));
        await Json(await Send("boss", HttpMethod.Post, "timeoff-requests/1/undo", new { confirm = true }));
        Assert.Equal("Cancelled", StatusOf(1));
    }

    [Fact]
    public async Task WhoCanCover_GoesByTheDaysOff_NotByTheDayOfTheApproval()
    {
        Request(1, Ana);
        await Json(await Approve(1));
        Task<HttpResponseMessage> Free(DateTime day) => Send("boss", HttpMethod.Get,
            $"scheduleshifts/replacement-candidates?start={day.AddHours(7):yyyy-MM-ddTHH:mm:ss}Z&end={day.AddHours(15):yyyy-MM-ddTHH:mm:ss}Z");
        async Task<bool> AnaIsFree(DateTime day) => (await Json(await Free(day))).EnumerateArray().Any(p => p.GetProperty("personId").GetInt32() == Ana);

        Assert.True(await AnaIsFree(Today));
        Assert.False(await AnaIsFree(Weekday));
        await Json(await Undo("boss", 1));
        Assert.True(await AnaIsFree(Weekday));
    }
}
