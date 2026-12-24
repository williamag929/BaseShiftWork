using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Replacements;

/// <summary>A manager offers a shift to some people and each answers from their phone.</summary>
public sealed class ShiftOfferTests : IDisposable
{
    private const string C = "offer-a", Other = "offer-b";
    private const int Ana = 11, Bea = 12, Boss = 13, Cal = 14, Fore = 15, Stranger = 50, Lead = 16, Upd = 17, Nop = 18, Mine = 1, Theirs = 2;
    private const int Open = 100, Elsewhere = 101;
    private static readonly DateTime Today = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
    private static readonly DateTime Day = Today.AddDays(3);

    private readonly List<(string? To, string Subject, string Body)> _mail = new();
    private readonly List<(int Person, string Subject, string Body)> _offersSent = new();
    private readonly ApiPipeline _api;

    public ShiftOfferTests()
    {
        var mail = new Mock<INotificationService>();
        mail.Setup(m => m.SendEmailAsync(It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string? to, string subject, string body) => { lock (_mail) _mail.Add((to, subject, body)); return Task.CompletedTask; });
        mail.Setup(m => m.NotifyReplacementCandidates(It.IsAny<string>(), It.IsAny<IEnumerable<(int, string?, string?)>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
            .ReturnsAsync((string _, IEnumerable<(int personId, string? email, string? phone)> targets, string _, string subject, string message, string? _) =>
            {
                lock (_offersSent) _offersSent.AddRange(targets.Select(t => (t.personId, subject, message)));
                return new NotificationBatchResult { Attempted = targets.Count(), Succeeded = targets.Count() };
            });
        _api = new ApiPipeline { Replace = services => { services.RemoveAll<INotificationService>(); services.AddSingleton(mail.Object); } };

        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        foreach (var company in new[] { C, Other })
        {
            db.Companies.Add(new Company { CompanyId = company, Name = company, Address = "", PhoneNumber = "", Email = "a@example.test", TimeZone = "UTC" });
            db.CompanySettings.Add(new CompanySettings { CompanyId = company, DefaultTimeZone = "UTC", AllowEmployeeShiftSwaps = false, AllowOverlappingShifts = false, MaximumDailyHours = null, MaximumWeeklyHours = null, MinimumHoursBetweenShifts = null, MaximumConsecutiveWorkDays = null });
        }
        foreach (var (id, name) in new[] { (Mine, "Mine"), (Theirs, "Theirs") })
            db.Locations.Add(new Location { LocationId = id, CompanyId = C, Name = name, Address = "1 Main", City = "", State = "", Country = "US", ZipCode = "0", GeoCoordinates = "", RatioMax = 100, Status = "Active", TimeZone = "UTC" });
        foreach (var (id, name, company) in new[] { (Ana, "ana", C), (Bea, "bea", C), (Boss, "boss", C), (Cal, "cal", C), (Fore, "fore", C), (Stranger, "stranger", Other), (Lead, "lead", C), (Upd, "upd", C), (Nop, "nop", C) })
            db.Persons.Add(new Person { PersonId = id, CompanyId = company, Name = name, Email = $"{name}@example.test", Status = "Active", PreferredLanguage = name == "bea" ? "es" : "en" });
        db.Schedules.Add(Shift(Open, Cal, Mine, Day.AddHours(7), Day.AddHours(15)));
        db.Schedules.Add(Shift(Elsewhere, Cal, Theirs, Day.AddDays(1).AddHours(7), Day.AddDays(1).AddHours(15)));
        db.SaveChanges();

        new PermissionSeedService(db).SeedAsync().GetAwaiter().GetResult();
        var all = db.Permissions.ToList();
        IEnumerable<Permission> Only(params string[] keys) => all.Where(p => keys.Contains(p.Key));
        Member(db, "ana", "Employee", Only("shift-offers.respond", "locations.all"));
        Member(db, "bea", "Employee B", Only("shift-offers.respond", "locations.all"));
        Member(db, "cal", "Employee C", Only("shift-offers.respond", "locations.all"));
        Member(db, "boss", "Office", all);
        Member(db, "fore", "Foreman", all.Where(p => p.Key != "locations.all"));
        db.UserLocationScopes.Add(new UserLocationScope { CompanyId = C, CompanyUserId = "cu-fore", LocationId = Mine });
        Member(db, "lead", "Scheduler", Only("schedules.update", "locations.all"));
        Member(db, "upd", "Cover", Only("replacement-requests.update", "shift-offers.respond", "locations.all"));
        Member(db, "nop", "No answers", Only("locations.all"));
        db.SaveChanges();
    }

    public void Dispose() => _api.Dispose();

    private static Schedule Shift(int id, int person, int site, DateTime start, DateTime end, string status = "published") => new()
    {
        ScheduleId = id, CompanyId = C, Name = "Shift", PersonId = person.ToString(), LocationId = site, StartDate = start, EndDate = end, Status = status,
    };

    private static void Member(ShiftWorkContext db, string name, string roleName, IEnumerable<Permission> permissions)
    {
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = $"cu-{name}", Uid = $"{name}-uid", Email = $"{name}@example.test", DisplayName = name, CompanyId = C, IsActive = true });
        var role = new Role { CompanyId = C, Name = roleName, Description = "", Status = "Active" };
        db.Add(role);
        db.SaveChanges();
        foreach (var permission in permissions.ToList()) db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        db.UserRoles.Add(new UserRole { CompanyUserId = $"cu-{name}", CompanyId = C, RoleId = role.RoleId });
    }

    private void Change(Action<ShiftWorkContext> change)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        change(db);
        db.SaveChanges();
    }

    private T Read<T>(Func<ShiftWorkContext, T> read)
    {
        using var scope = _api.Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<ShiftWorkContext>());
    }

    private string Holder(int shift = Open) => Read(db => db.Schedules.Single(s => s.ScheduleId == shift).PersonId);

    private Task<HttpResponseMessage> Send(string who, HttpMethod method, string path, object? body = null, string company = C)
    {
        var client = _api.CreateClient();
        var id = who switch { "lead" => Lead, "upd" => Upd, "ana" => Ana, "bea" => Bea, "cal" => Cal, "fore" => Fore, _ => Boss };
        var token = ApiToken.Create(new Person { PersonId = id, CompanyId = C, Email = $"{who}@example.test" }, $"{who}-uid",
            _api.Services.GetRequiredService<SigningKeys>().Current, 1);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var request = new HttpRequestMessage(method, $"/api/companies/{company}/{path}");
        if (body != null) request.Content = JsonContent.Create(body);
        return client.SendAsync(request);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private async Task<int> Ask(int shift = Open, string who = "boss") =>
        (await Json(await Send(who, HttpMethod.Post, "replacement-requests", new { shiftId = shift }))).GetProperty("requestId").GetInt32();

    private async Task<int> Offer(int[] people, int shift = Open, string channel = "push", string who = "boss")
    {
        var request = await Ask(shift, who);
        await Json(await Send(who, HttpMethod.Post, $"replacement-requests/{request}/notify", new { personIds = people, channel }));
        return request;
    }

    private async Task<List<JsonElement>> Mine_(string who) =>
        (await Json(await Send(who, HttpMethod.Get, "shift-offers"))).EnumerateArray().ToList();

    private Task<HttpResponseMessage> Accept(string who, JsonElement offer) =>
        Send(who, HttpMethod.Post, $"shift-offers/{offer.GetProperty("offerId").GetInt32()}/accept", new { version = offer.GetProperty("version").GetString() });

    private Task<HttpResponseMessage> Decline(string who, JsonElement offer) =>
        Send(who, HttpMethod.Post, $"shift-offers/{offer.GetProperty("offerId").GetInt32()}/decline");

    private static async Task Refused(HttpResponseMessage response, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"{(int)response.StatusCode} {text}");
        Assert.Equal(code, JsonDocument.Parse(text).RootElement.GetProperty("code").GetString());
    }

    private async Task<Dictionary<int, string>> Answers(int shift = Open) =>
        (await Json(await Send("boss", HttpMethod.Get, $"replacement-requests/shift/{shift}/offers"))).GetProperty("offers")
            .EnumerateArray().ToDictionary(o => o.GetProperty("personId").GetInt32(), o => o.GetProperty("answer").GetString()!);

    private string[] Told(string to) { lock (_mail) return _mail.Where(m => m.To == $"{to}@example.test").Select(m => m.Subject).ToArray(); }

    [Fact]
    public async Task WhoIsAskedSeesTheShiftAndNobodyElseDoes()
    {
        await Offer(new[] { Ana, Bea, Cal, Stranger });

        var offer = Assert.Single(await Mine_("ana"));
        Assert.Equal(Day.AddHours(7), offer.GetProperty("start").GetDateTime().ToUniversalTime());
        Assert.Equal(Day.AddHours(15), offer.GetProperty("end").GetDateTime().ToUniversalTime());
        Assert.Equal("Mine", offer.GetProperty("locationName").GetString());
        Assert.Equal(8, offer.GetProperty("weekHours").GetDecimal());
        Assert.False(offer.GetProperty("needsManager").GetBoolean());
        // Cal already has the shift.
        Assert.Empty(await Mine_("cal"));
        Assert.Equal(new[] { Ana, Bea }, (await Answers()).Keys.Order().ToArray());
        Assert.All((await Answers()).Values, answer => Assert.Equal("waiting", answer));
    }

    [Fact]
    public async Task TheFirstToAcceptGetsItAndTheOthersAreToldSomebodyElseDid()
    {
        await Offer(new[] { Ana, Bea });
        var ana = Assert.Single(await Mine_("ana"));
        var bea = Assert.Single(await Mine_("bea"));

        Assert.Equal("accepted", (await Json(await Accept("bea", bea))).GetProperty("status").GetString());

        Assert.Equal(Bea.ToString(), Holder());
        Assert.Empty(await Mine_("ana"));
        Assert.Empty(await Mine_("bea"));
        await Refused(await Accept("ana", ana), "taken");
        Assert.Equal("accepted", (await Answers())[Bea]);
        Assert.Contains(Told("boss"), subject => subject.Contains("accepted", StringComparison.OrdinalIgnoreCase));
        // Sent again because the answer was lost.
        Assert.Equal("accepted", (await Json(await Accept("bea", bea))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task OfTwoAtOnceOnlyOneGetsIt()
    {
        await Offer(new[] { Ana, Bea });
        var ana = Assert.Single(await Mine_("ana"));
        var bea = Assert.Single(await Mine_("bea"));

        var done = await Task.WhenAll(Accept("ana", ana), Accept("bea", bea));

        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, done.Select(r => r.StatusCode).Order().ToArray());
        Assert.Contains(Holder(), new[] { Ana.ToString(), Bea.ToString() });
    }

    [Fact]
    public async Task AnOfferIsOnlyItsPersonsToAnswer()
    {
        await Offer(new[] { Ana });
        var offer = Assert.Single(await Mine_("ana"));

        Assert.Equal(HttpStatusCode.NotFound, (await Accept("bea", offer)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Decline("bea", offer)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("ana", HttpMethod.Get, "shift-offers", company: Other)).StatusCode);
        Assert.Equal(Cal.ToString(), Holder());
    }

    [Fact]
    public async Task ADeclinedOneGoesAndComesBackWhenOfferedAgain()
    {
        var request = await Offer(new[] { Ana, Bea });

        Assert.True((await Decline("ana", Assert.Single(await Mine_("ana")))).IsSuccessStatusCode);
        Assert.Empty(await Mine_("ana"));
        Assert.Equal("declined", (await Answers())[Ana]);
        Assert.Empty(Told("boss"));
        Assert.True((await Decline("bea", Assert.Single(await Mine_("bea")))).IsSuccessStatusCode);
        Assert.Single(Told("boss"));

        Assert.Equal(request, await Offer(new[] { Ana }));
        Assert.Single(await Mine_("ana"));
        Assert.Equal("waiting", (await Answers())[Ana]);
    }

    [Fact]
    public async Task AShiftThatChangedIsNeverAcceptedAsItWas()
    {
        await Offer(new[] { Ana });
        var old = Assert.Single(await Mine_("ana"));

        Change(db => db.Schedules.Single(s => s.ScheduleId == Open).StartDate = Day.AddHours(5));

        Assert.Empty(await Mine_("ana"));
        await Refused(await Accept("ana", old), "changed");
        Assert.Equal(Cal.ToString(), Holder());
        Assert.Equal("changed", (await Answers())[Ana]);

        await Offer(new[] { Ana });
        var fresh = Assert.Single(await Mine_("ana"));
        Assert.Equal(Day.AddHours(5), fresh.GetProperty("start").GetDateTime().ToUniversalTime());
        // A card drawn before the change is refused even now that the new one is there.
        await Refused(await Accept("ana", old), "changed");
        Assert.True((await Accept("ana", fresh)).IsSuccessStatusCode);
    }

    [Theory]
    [InlineData("given")]
    [InlineData("voided")]
    [InlineData("deleted")]
    [InlineData("cancelled")]
    public async Task OnceItIsSettledAnotherWayTheOfferGoes(string how)
    {
        var request = await Offer(new[] { Ana });
        var offer = Assert.Single(await Mine_("ana"));

        if (how == "cancelled") Assert.True((await Send("boss", HttpMethod.Delete, $"replacement-requests/{request}")).IsSuccessStatusCode);
        else Change(db =>
        {
            var shift = db.Schedules.Single(s => s.ScheduleId == Open);
            if (how == "given") shift.PersonId = Bea.ToString();
            else if (how == "voided") shift.Status = "void";
            else db.Schedules.Remove(shift);
        });

        Assert.Empty(await Mine_("ana"));
        Assert.Equal(HttpStatusCode.Conflict, (await Accept("ana", offer)).StatusCode);
        if (how == "given") Assert.Equal(Bea.ToString(), Holder());
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("overlap")]
    [InlineData("inactive")]
    public async Task WhatHappenedToThePersonSinceTheOfferIsCheckedAgain(string what)
    {
        await Offer(new[] { Ana });
        var offer = Assert.Single(await Mine_("ana"));

        Change(db =>
        {
            if (what == "leave")
                db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 1, CompanyId = C, PersonId = Ana, Type = "PTO", Status = "Approved", StartDate = Day, EndDate = Day });
            else if (what == "overlap") db.Schedules.Add(Shift(300, Ana, Theirs, Day.AddHours(9), Day.AddHours(12)));
            else db.Persons.Single(p => p.PersonId == Ana).Status = "Inactive";
        });

        Assert.False((await Accept("ana", offer)).IsSuccessStatusCode);
        Assert.Equal(Cal.ToString(), Holder());
    }

    [Fact]
    public async Task AWarningWaitsForTheManager()
    {
        Change(db => db.CompanySettings.Single(s => s.CompanyId == C).MaximumWeeklyHours = 4);
        var request = await Offer(new[] { Ana });
        var offer = Assert.Single(await Mine_("ana"));

        // Saying so in the body changes nothing: only a manager may accept a warning.
        var said = await Json(await Send("ana", HttpMethod.Post, $"shift-offers/{offer.GetProperty("offerId").GetInt32()}/accept",
            new { version = offer.GetProperty("version").GetString(), acceptWarnings = true, personId = Bea }));

        Assert.Equal("needs_manager", said.GetProperty("status").GetString());
        Assert.Equal(Cal.ToString(), Holder());
        Assert.True(Assert.Single(await Mine_("ana")).GetProperty("needsManager").GetBoolean());
        Assert.Equal("asked", (await Answers())[Ana]);
        Assert.Single(Told("boss"));

        await Json(await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Ana, acceptWarnings = true }));
        Assert.Equal(Ana.ToString(), Holder());
        Assert.Empty(await Mine_("ana"));
        Assert.Equal("accepted", (await Answers())[Ana]);
    }

    [Fact]
    public async Task ANightShiftEndsTheNextDay()
    {
        // As the web grid saves it: both times on the same date.
        Change(db => { var s = db.Schedules.Single(x => x.ScheduleId == Open); s.StartDate = Day.AddHours(22); s.EndDate = Day.AddHours(6); });
        await Offer(new[] { Ana });

        var offer = Assert.Single(await Mine_("ana"));
        Assert.Equal(Day.AddDays(1).AddHours(6), offer.GetProperty("end").GetDateTime().ToUniversalTime());
        Assert.Equal(8, offer.GetProperty("weekHours").GetDecimal());
        Assert.True((await Accept("ana", offer)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task OfAShiftBeingWorkedTheRestIsOfferedAndSaidSo()
    {
        var now = DateTime.UtcNow;
        var start = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc).AddHours(-2);
        Change(db => { var s = db.Schedules.Single(x => x.ScheduleId == Open); s.StartDate = start; s.EndDate = start.AddHours(8); });
        await Offer(new[] { Ana });
        var whole = Assert.Single(await Mine_("ana"));
        Assert.False(whole.GetProperty("isRest").GetBoolean());

        var seen = await Json(await Send("boss", HttpMethod.Get, $"replacement-requests/shift/{Open}/offers"));
        Assert.False(seen.GetProperty("isRest").GetBoolean());
        Change(db => db.ShiftEvents.Add(new ShiftEvent { EventLogId = Guid.NewGuid(), CompanyId = C, PersonId = Cal, EventType = "clockin", EventDate = start, LocationId = Mine }));

        Assert.True((await Json(await Send("boss", HttpMethod.Get, $"replacement-requests/shift/{Open}/offers"))).GetProperty("isRest").GetBoolean());

        // Whoever saw the whole shift is not given part of it without being told.
        await Refused(await Accept("ana", whole), "changed");
        var rest = Assert.Single(await Mine_("ana"));
        Assert.True(rest.GetProperty("isRest").GetBoolean());
        Assert.True(rest.GetProperty("start").GetDateTime().ToUniversalTime() > start.AddHours(1));
        Assert.True((await Accept("ana", rest)).IsSuccessStatusCode);
        Assert.Equal(Cal.ToString(), Holder());
        Assert.Equal(1, Read(db => db.Schedules.Count(s => s.PersonId == Ana.ToString())));
    }

    [Fact]
    public async Task ADraftIsNotOffered()
    {
        Change(db => db.Schedules.Single(s => s.ScheduleId == Open).Status = "unpublished");
        var request = await Ask();

        var response = await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/notify", new { personIds = new[] { Ana }, channel = "push" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await Mine_("ana"));
    }

    [Fact]
    public async Task ASiteForemanOffersOnlyHisSitesAndToPeopleHeSees()
    {
        Change(db => db.Schedules.Add(Shift(301, Ana, Mine, Day.AddDays(5).AddHours(7), Day.AddDays(5).AddHours(15))));

        Assert.Equal(HttpStatusCode.NotFound, (await Send("fore", HttpMethod.Post, "replacement-requests", new { shiftId = Elsewhere })).StatusCode);
        var mine = await Ask(Open, "fore");
        Assert.Equal(HttpStatusCode.NotFound, (await Send("fore", HttpMethod.Post, $"replacement-requests/{mine}/notify", new { personIds = new[] { Ana, Bea }, channel = "push" })).StatusCode);
        Assert.True((await Send("fore", HttpMethod.Post, $"replacement-requests/{mine}/notify", new { personIds = new[] { Ana }, channel = "push" })).IsSuccessStatusCode);
        Assert.True((await Send("fore", HttpMethod.Get, $"replacement-requests/shift/{Open}/offers")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("fore", HttpMethod.Get, $"replacement-requests/shift/{Elsewhere}/offers")).StatusCode);
    }

    [Fact]
    public async Task TheEmailIsInEachPersonsLanguageWithTheSitesTime()
    {
        await Offer(new[] { Ana, Bea }, channel: "email");

        var english = _offersSent.Single(m => m.Person == Ana);
        var spanish = _offersSent.Single(m => m.Person == Bea);
        Assert.Contains("7:00 AM", english.Body);
        Assert.Contains("Loqzen app", english.Body);
        Assert.DoesNotContain("Reply", english.Body);
        Assert.Contains("app de Loqzen", spanish.Body);
        Assert.Contains("7:00", spanish.Body);
        Assert.Single(await Mine_("ana"));
    }

    [Fact]
    public async Task UndoingTimeOffClosesWhatWasOpenOnThoseDays()
    {
        Change(db => db.TimeOffRequests.Add(new TimeOffRequest { TimeOffRequestId = 5, CompanyId = C, PersonId = Cal, Type = "Sick", Status = "Approved", StartDate = Day, EndDate = Day }));
        await Offer(new[] { Ana });
        await Offer(new[] { Ana }, Elsewhere);
        Assert.Equal(2, (await Mine_("ana")).Count);

        await Json(await Send("boss", HttpMethod.Post, "timeoff-requests/5/undo", new { }));

        // The one on a day the person was never away stays.
        var left = Assert.Single(await Mine_("ana"));
        Assert.Equal("Theirs", left.GetProperty("locationName").GetString());
        Assert.Equal("closed", (await Answers())[Ana]);
    }

    [Fact]
    public async Task AYesToAShiftThatChangedIsNotConfirmed()
    {
        Change(db => db.CompanySettings.Single(s => s.CompanyId == C).MaximumWeeklyHours = 4);
        var request = await Offer(new[] { Ana });
        await Json(await Accept("ana", Assert.Single(await Mine_("ana"))));
        Change(db => db.Schedules.Single(s => s.ScheduleId == Open).StartDate = Day.AddHours(5));

        var refused = await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Ana, acceptWarnings = true });

        await Refused(refused, "changed");
        Assert.Equal(Cal.ToString(), Holder());
    }

    [Fact]
    public async Task AskingAgainDoesNotForgetAYesThatWaits()
    {
        Change(db => db.CompanySettings.Single(s => s.CompanyId == C).MaximumWeeklyHours = 4);
        await Offer(new[] { Ana });
        await Json(await Accept("ana", Assert.Single(await Mine_("ana"))));

        await Offer(new[] { Ana, Bea });

        Assert.Equal("asked", (await Answers())[Ana]);
    }

    [Fact]
    public async Task AYesThatWaitsSaysWhy()
    {
        Change(db => db.CompanySettings.Single(s => s.CompanyId == C).MaximumWeeklyHours = 4);
        await Offer(new[] { Ana });
        await Json(await Accept("ana", Assert.Single(await Mine_("ana"))));

        var answer = (await Json(await Send("boss", HttpMethod.Get, $"replacement-requests/shift/{Open}/offers"))).GetProperty("offers")[0];

        var why = Assert.Single(answer.GetProperty("why").EnumerateArray().ToList());
        Assert.Equal("weekly_max", why.GetProperty("code").GetString());
        Assert.Equal(8, why.GetProperty("hours").GetDecimal());
    }

    [Fact]
    public async Task SendingSaysWhoCannotAnswerAndCountsOnlyWhoWasAsked()
    {
        var request = await Ask();

        var sent = await Json(await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/notify",
            new { personIds = new[] { Ana, Nop, Cal, Stranger }, channel = "email" }));

        Assert.Equal(2, sent.GetProperty("offered").GetInt32());
        Assert.Equal(0, sent.GetProperty("failed").GetInt32());
        var cannot = Assert.Single(sent.GetProperty("cannotAnswer").EnumerateArray().ToList());
        Assert.Equal((Nop, "no_permission"), (cannot.GetProperty("personId").GetInt32(), cannot.GetProperty("reason").GetString()));
        Assert.Equal("cannot", (await Answers())[Nop]);

        var pushed = await Json(await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/notify", new { personIds = new[] { Ana }, channel = "push" }));
        Assert.Equal("no_app", pushed.GetProperty("cannotAnswer")[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task TwoSendsAndTwoOpeningsAtOnceMakeOneOfEach()
    {
        var opened = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Ask()));
        var request = Assert.Single(opened.Distinct());
        Assert.Equal(1, Read(db => db.ReplacementRequests.Count()));

        var sent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            Send("boss", HttpMethod.Post, $"replacement-requests/{request}/notify", new { personIds = new[] { Ana }, channel = "push" })));

        Assert.All(sent, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, Read(db => db.ShiftOffers.Count()));
    }

    [Fact]
    public async Task WhoeverMayEditTheScheduleCanHandTheShiftOver()
    {
        await Offer(new[] { Bea });
        var request = await Ask(Open, "lead");

        await Json(await Send("lead", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Ana, acceptWarnings = false }));

        Assert.Equal(Ana.ToString(), Holder());
        Assert.Empty(await Mine_("bea"));
    }

    [Fact]
    public async Task NobodyOverridesTheRulesForThemselvesWithoutEditingSchedules()
    {
        Change(db => db.CompanySettings.Single(s => s.CompanyId == C).MaximumWeeklyHours = 4);
        var request = await Ask();

        var response = await Send("upd", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Upd, acceptWarnings = true });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(Cal.ToString(), Holder());
        await Json(await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Boss, acceptWarnings = true }));
        Assert.Equal(Boss.ToString(), Holder());
    }

    [Fact]
    public async Task ASiteForemanNeitherCancelsNorGivesAnotherSitesShift()
    {
        // His own shift at the other site: he reads it, and may not change it.
        Change(db =>
        {
            db.Schedules.Add(Shift(302, Fore, Theirs, Day.AddDays(5).AddHours(7), Day.AddDays(5).AddHours(15)));
            db.Schedules.Add(Shift(304, Bea, Mine, Day.AddDays(6).AddHours(7), Day.AddDays(6).AddHours(15)));
        });
        var request = await Ask(302);

        Assert.Equal(HttpStatusCode.NotFound, (await Send("fore", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Bea })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send("fore", HttpMethod.Delete, $"replacement-requests/{request}")).StatusCode);
        Assert.Equal(Fore.ToString(), Holder(302));
        Assert.Equal("Open", Read(db => db.ReplacementRequests.Single().Status));
    }

    [Fact]
    public async Task ANewRoleMayAnswerUnlessTheSenderKnowsAndLeftItOut()
    {
        async Task<List<string?>> Create(object role) =>
            (await Json(await Send("boss", HttpMethod.Post, "roles", role))).GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToList();

        Assert.Contains("shift-offers.respond", await Create(new { name = "Old page", description = "d", status = "Active", companyId = C, knowsAllSites = true }));
        Assert.DoesNotContain("shift-offers.respond", await Create(new { name = "New page", description = "d", status = "Active", companyId = C, knowsAllSites = true, knowsShiftOffers = true }));
    }

    [Fact]
    public async Task EveryRoleThatExistedMayAnswerAndARemovalStays()
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        db.RolePermissions.RemoveRange(db.RolePermissions.Where(r => r.Permission.Key == "shift-offers.respond").ToList());
        db.SaveChanges();
        db.Permissions.Remove(db.Permissions.Single(p => p.Key == "shift-offers.respond"));
        db.SaveChanges();

        await new PermissionSeedService(db).SeedAsync();
        Assert.Equal(db.Roles.Count(), db.RolePermissions.Count(r => r.Permission.Key == "shift-offers.respond"));

        db.RolePermissions.Remove(db.RolePermissions.First(r => r.Permission.Key == "shift-offers.respond"));
        db.SaveChanges();
        await new PermissionSeedService(db).SeedAsync();
        Assert.Equal(db.Roles.Count() - 1, db.RolePermissions.Count(r => r.Permission.Key == "shift-offers.respond"));
    }

    private async Task<int> SaidYes(string who = "ana", int person = Ana, int shift = Open)
    {
        // Every shift here is longer than this, so a yes has to wait for a manager.
        Change(db => db.CompanySettings.Single(s => s.CompanyId == C).MaximumWeeklyHours = 4);
        var request = await Offer(new[] { person }, shift);
        var offer = (await Mine_(who)).Single(o => o.GetProperty("offerId").GetInt32()
            == Read(db => db.ShiftOffers.Single(x => x.RequestId == request && x.PersonId == person).ShiftOfferId));
        Assert.Equal("needs_manager", (await Json(await Accept(who, offer))).GetProperty("status").GetString());
        return request;
    }

    private async Task<List<JsonElement>> Waiting(string who = "boss") =>
        (await Json(await Send(who, HttpMethod.Get, "replacement-requests/waiting"))).EnumerateArray().ToList();

    [Fact]
    public async Task AYesThatWaitsIsListedForTheManager()
    {
        Assert.Empty(await Waiting());
        var request = await SaidYes();

        var waiting = Assert.Single(await Waiting());
        Assert.Equal(Open, waiting.GetProperty("shiftId").GetInt32());
        Assert.Equal(request, waiting.GetProperty("requestId").GetInt32());
        Assert.Equal(Ana, waiting.GetProperty("personId").GetInt32());
        Assert.Equal("ana", waiting.GetProperty("name").GetString());
        Assert.Equal("cal", waiting.GetProperty("holderName").GetString());
        Assert.Equal("Mine", waiting.GetProperty("locationName").GetString());
        Assert.False(waiting.GetProperty("isRest").GetBoolean());
        Assert.Equal(Day.AddHours(7), waiting.GetProperty("start").GetDateTime().ToUniversalTime());
        Assert.Equal(Day.AddHours(15), waiting.GetProperty("end").GetDateTime().ToUniversalTime());
        Assert.Contains(waiting.GetProperty("why").EnumerateArray(), c => c.GetProperty("code").GetString() == "weekly_max");
        // Whoever may only edit the schedule may hand it over, so sees it too.
        Assert.Single(await Waiting("lead"));
        Assert.Equal(HttpStatusCode.Forbidden, (await Send("ana", HttpMethod.Get, "replacement-requests/waiting")).StatusCode);

        var version = waiting.GetProperty("version").GetString();
        await Refused(await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Ana, acceptWarnings = true, version = version + "0" }), "changed");
        Assert.Equal(Cal.ToString(), Holder());
        await Json(await Send("boss", HttpMethod.Post, $"replacement-requests/{request}/accept", new { personId = Ana, acceptWarnings = true, version }));
        Assert.Equal(Ana.ToString(), Holder());
        Assert.Empty(await Waiting());
    }

    [Theory]
    [InlineData("declined")]
    [InlineData("taken")]
    [InlineData("changed")]
    [InlineData("voided")]
    [InlineData("cancelled")]
    [InlineData("over")]
    [InlineData("another company's")]
    public async Task WhatCanNoLongerBeConfirmedIsNotListed(string what)
    {
        var request = await SaidYes();
        Assert.Single(await Waiting());

        Change(db =>
        {
            var shift = db.Schedules.Single(s => s.ScheduleId == Open);
            var offer = db.ShiftOffers.Single(o => o.RequestId == request);
            if (what == "declined") offer.Answer = ShiftOffer.Declined;
            else if (what == "taken") shift.PersonId = Bea.ToString();
            else if (what == "changed") shift.StartDate = Day.AddHours(5);
            else if (what == "voided") shift.Status = "void";
            else if (what == "cancelled") db.ReplacementRequests.Single(r => r.RequestId == request).Status = "Cancelled";
            else if (what == "over")
            {
                shift.StartDate = offer.StartDate = Today.AddDays(-3).AddHours(7);
                shift.EndDate = offer.EndDate = Today.AddDays(-3).AddHours(15);
            }
            else offer.CompanyId = Other;
        });

        Assert.Empty(await Waiting());
    }

    [Fact]
    public async Task ASiteLimitedManagerSeesOnlyWhatTheyMayConfirm()
    {
        // Ana works at the foreman's site, so he sees her; Bea does not, so he doesn't.
        Change(db => db.Schedules.Add(Shift(301, Ana, Mine, Day.AddDays(5).AddHours(7), Day.AddDays(5).AddHours(15))));
        await SaidYes();
        await SaidYes("bea", Bea);
        await SaidYes("ana", Ana, Elsewhere);

        static (int Shift, int Person) Key(JsonElement w) => (w.GetProperty("shiftId").GetInt32(), w.GetProperty("personId").GetInt32());
        var all = await Waiting();
        Assert.Equal(new[] { (Open, Ana), (Open, Bea), (Elsewhere, Ana) }, all.Select(Key).Order().ToArray());
        var listed = (await Waiting("fore")).Select(Key).ToArray();
        Assert.Equal(new[] { (Open, Ana) }, listed);

        // The list and accept agree. The refused ones first: giving a shift away closes its other answers.
        foreach (var w in all.OrderBy(w => listed.Contains(Key(w))))
        {
            var said = await Send("fore", HttpMethod.Post, $"replacement-requests/{w.GetProperty("requestId").GetInt32()}/accept",
                new { personId = Key(w).Person, acceptWarnings = true, version = w.GetProperty("version").GetString() });
            Assert.Equal(listed.Contains(Key(w)) ? HttpStatusCode.OK : HttpStatusCode.NotFound, said.StatusCode);
        }
    }
}
