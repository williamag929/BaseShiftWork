using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.ShiftEvents;

/// <summary>The same calls the apps make, through sign-in, permissions and filters.</summary>
public sealed class PunchPipelineTests : IDisposable
{
    private const string Company = "pipe-a";
    private const string Elsewhere = "pipe-b";
    private const int Ana = 1;
    private const int Ben = 2;
    private const int Boss = 3;
    private const int Stranger = 4;

    private ApiPipeline? _api;

    public void Dispose() => _api?.Dispose();

    private ApiPipeline Start()
    {
        _api = new ApiPipeline();
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        foreach (var id in new[] { Company, Elsewhere })
            db.Companies.Add(new Company { CompanyId = id, Name = id, Address = "", PhoneNumber = "", Email = $"{id}@example.test", TimeZone = "UTC" });
        foreach (var (id, name, company) in new[] { (Ana, "ana", Company), (Ben, "ben", Company), (Boss, "boss", Company), (Stranger, "sam", Elsewhere) })
            db.Persons.Add(new Person { PersonId = id, CompanyId = company, Name = name, Email = $"{name}@example.test", Status = "Active" });
        Member(db, "ana", "shift-events.create");
        Member(db, "boss", "shift-events.create", "shift-events.update", "companies.update");
        db.SaveChanges();
        return _api;
    }

    /// <summary>The one who corrects has no locations.all: they do so for the people of their site.</summary>
    private void GiveTheBossASite()
    {
        using var scope = _api!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShiftWorkContext>();
        db.Locations.Add(new Location { LocationId = 1, CompanyId = Company, Name = "Yard", Address = "1 Main", City = "", State = "", Country = "US", ZipCode = "0", GeoCoordinates = "", RatioMax = 100, Status = "Active", TimeZone = "UTC" });
        db.UserLocationScopes.Add(new UserLocationScope { CompanyId = Company, CompanyUserId = "cu-boss", LocationId = 1 });
        foreach (var person in new[] { Ana, Ben })
            db.Schedules.Add(new Schedule { ScheduleId = person, CompanyId = Company, Name = "Shift", PersonId = person.ToString(), LocationId = 1, StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddHours(8), Status = "published" });
        db.SaveChanges();
    }

    private static void Member(ShiftWorkContext db, string name, params string[] keys)
    {
        db.CompanyUsers.Add(new CompanyUser { CompanyUserId = $"cu-{name}", Uid = $"{name}-uid", Email = $"{name}@example.test", DisplayName = name, CompanyId = Company, IsActive = true });
        var role = new Role { CompanyId = Company, Name = $"role-{name}", Description = "", Status = "Active" };
        db.Add(role);
        db.SaveChanges();
        foreach (var key in keys)
        {
            var permission = db.Permissions.FirstOrDefault(p => p.Key == key);
            if (permission == null)
            {
                db.Add(permission = new Permission { Key = key, Name = key });
                db.SaveChanges();
            }
            db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = permission.PermissionId });
        }
        db.UserRoles.Add(new UserRole { CompanyUserId = $"cu-{name}", CompanyId = Company, RoleId = role.RoleId });
    }

    private HttpClient As(string? name, int id = 0, string company = Company)
    {
        var client = _api!.CreateClient();
        if (name == null) return client;
        var person = new Person { PersonId = id, CompanyId = company, Email = $"{name}@example.test" };
        var token = ApiToken.Create(person, $"{name}-uid", _api.Services.GetRequiredService<SigningKeys>().Current, 1);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task<HttpResponseMessage> Tablet(HttpClient client, int person, string company = Company) =>
        client.PostAsJsonAsync($"api/kiosk/{company}/clock", new { personId = person, eventType = "ClockIn", eventLogId = Guid.NewGuid() });

    private static Task<HttpResponseMessage> Older(HttpClient client, int person) =>
        client.PostAsJsonAsync($"api/companies/{Company}/shiftevents",
            new { eventLogId = Guid.NewGuid(), companyId = Company, personId = person, eventType = "clockin", eventDate = DateTime.UtcNow });

    [PostgresFact]
    public async Task WithoutATabletKey_ASignedInPersonNeedsThePermissionToCorrect()
    {
        Start();
        GiveTheBossASite();

        var other = await Tablet(As("ana", Ana), Ben);
        var own = await Tablet(As("ana", Ana), Ana);
        var forThem = await Tablet(As("boss", Boss), Ben);

        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode);
        Assert.Contains("no_permission", await own.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, forThem.StatusCode);
    }

    [PostgresFact]
    public async Task APhoneOfAnotherCompany_CannotClockAnyoneHere_WhileATabletWithoutASessionStillCan()
    {
        Start();

        var foreign = await Tablet(As("sam", Stranger, Elsewhere), Ana);
        var tablet = await Tablet(As(null), Ana);

        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.OK, tablet.StatusCode);
    }

    [PostgresFact]
    public async Task TheOlderRoute_TakesYourOwnPunchOnly()
    {
        Start();

        var own = await Older(As("ana", Ana), Ana);
        var other = await Older(As("ana", Ana), Ben);

        Assert.Equal(HttpStatusCode.Created, own.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Contains("other_person", await other.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task AChangedPunch_CannotBeMovedToSomebodyOfAnotherCompany()
    {
        Start();
        GiveTheBossASite();
        var client = As("boss", Boss);
        var id = Guid.NewGuid();
        object Punch(int person) => new { eventLogId = id, companyId = Company, personId = person, eventType = "clockin", eventDate = DateTime.UtcNow };
        (await client.PostAsJsonAsync($"api/companies/{Company}/shiftevents", Punch(Ben))).EnsureSuccessStatusCode();

        var moved = await client.PutAsJsonAsync($"api/companies/{Company}/shiftevents/{id}", Punch(Stranger));
        var kept = await client.PutAsJsonAsync($"api/companies/{Company}/shiftevents/{id}", Punch(Ana));

        Assert.Equal(HttpStatusCode.NotFound, moved.StatusCode);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
    }

    [PostgresFact]
    public async Task SampleData_IsForThoseWhoManageTheCompany()
    {
        Start();

        var employee = await As("ana", Ana).GetAsync($"api/companies/{Company}/sandbox/status");
        var outsider = await As("sam", Stranger, Elsewhere).PostAsync($"api/companies/{Company}/sandbox/reset", null);
        var manager = await As("boss", Boss).GetAsync($"api/companies/{Company}/sandbox/status");

        Assert.Equal(HttpStatusCode.Forbidden, employee.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, outsider.StatusCode);
        Assert.Equal(HttpStatusCode.OK, manager.StatusCode);
    }
}
