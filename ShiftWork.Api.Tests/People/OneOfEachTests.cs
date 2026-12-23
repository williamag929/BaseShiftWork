using ShiftWork.Api.Tests.TestHelpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.People;

/// <summary>One person per email and one active site per name, however they are written in.</summary>
public class OneOfEachTests
{
    private readonly string _database = Guid.NewGuid().ToString();

    public OneOfEachTests()
    {
        using var db = Context();
        db.Persons.Add(new Person { PersonId = 5, CompanyId = "A", Name = "Ana", Email = "ana@x.com", Status = "Active" });
        db.Persons.Add(new Person { PersonId = 6, CompanyId = "A", Name = "Old", Email = "old@x.com", Status = "Inactive" });
        db.Persons.Add(new Person { PersonId = 7, CompanyId = "A", Name = "Twin", Email = "ana@x.com", Status = "Active" });
        db.Locations.Add(Site(1, "North yard"));
        db.SaveChanges();
    }

    private static Location Site(int id, string name, string company = "A", string status = "Active", int radius = 100, string zone = "America/Bogota") => new()
    {
        LocationId = id, CompanyId = company, Name = name, Address = "1 Main", City = "", State = "", Country = "US",
        ZipCode = "", GeoCoordinates = "", RatioMax = radius, Status = status, TimeZone = zone,
    };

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

    private static PeopleService People(ShiftWorkContext db) => new(db, NullLogger<PeopleService>.Instance, new Mock<IPlanEnforcementService>().Object);
    private static LocationService Sites(ShiftWorkContext db) => new(db, NullLogger<LocationService>.Instance);

    [Theory]
    [InlineData("ANA@x.com ", false)]
    [InlineData("old@x.com", true)]
    public async Task ATakenEmail_IsNotAddedAgain_AndSaysWhetherThatPersonIsInactive(string email, bool inactive)
    {
        await using var db = Context();
        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() =>
            People(db).Add(new Person { CompanyId = "A", Name = "N", Email = email, Status = "Active" }));
        Assert.Equal(("person_email_taken", true, inactive), (refused.Code, refused.Conflict, refused.Inactive));
    }

    [Theory]
    [InlineData("bob(at)@x.com")]
    [InlineData("<bob@x.com>")]
    [InlineData("bob@x.com,")]
    [InlineData("bob@x")]
    public async Task AnEmailThatIsNotOne_IsRefused(string email)
    {
        await using var db = Context();
        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() =>
            People(db).Add(new Person { CompanyId = "A", Name = "N", Email = email, Status = "Active" }));
        Assert.Equal("person_email_invalid", refused.Code);
    }

    [Fact]
    public async Task ChangingAnEmailToSomebodyElses_IsRefused_ButPeopleWhoAlreadyShareOneCanBeEdited()
    {
        await using (var db = Context())
        {
            var twin = await db.Persons.SingleAsync(p => p.PersonId == 7);
            twin.Name = "Twin B";
            await People(db).Update(twin);
        }
        await using var second = Context();
        var old = await second.Persons.SingleAsync(p => p.PersonId == 6);
        old.Email = "Ana@x.com";
        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() => People(second).Update(old));
        Assert.Equal("person_email_taken", refused.Code);
        await using var check = Context();
        Assert.Equal("old@x.com", (await check.Persons.SingleAsync(p => p.PersonId == 6)).Email);
    }

    [Theory]
    [InlineData("(305) 555-0101 ext. 4", "+1 305 555 0101")]
    [InlineData("305.555.0101 x12", "3055550101")]
    [InlineData("+57 300 123 4567", "573001234567")]
    public void TheSameNumber_IsSeenAsTheSame(string one, string other) =>
        Assert.Equal(CompanyRecords.PhoneKey(one), CompanyRecords.PhoneKey(other));

    [Fact]
    public void ACountryCodeOtherThanTheUnitedStates_IsPartOfTheNumber() =>
        Assert.NotEqual(CompanyRecords.PhoneKey("+57 300 123 4567"), CompanyRecords.PhoneKey("300 123 4567"));

    [Theory]
    [InlineData(" north YARD ", "Active", 100, "America/Bogota", "location_name_taken")]
    [InlineData("South", "Active", 29, "America/Bogota", "location_radius_invalid")]
    [InlineData("South", "Active", 5001, "America/Bogota", "location_radius_invalid")]
    [InlineData("South", "Active", 100, "Miami time", "location_timezone_invalid")]
    public async Task ASiteThatCannotBe_IsRefused(string name, string status, int radius, string zone, string code)
    {
        await using var db = Context();
        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() => Sites(db).Add(Site(2, name, status: status, radius: radius, zone: zone)));
        Assert.Equal(code, refused.Code);
    }

    [Fact]
    public async Task ASiteName_CanBeReusedOnceTheOtherIsInactive_AndByAnotherCompany()
    {
        await using var db = Context();
        await Sites(db).Add(Site(2, "North yard", company: "B"));
        await Sites(db).Add(Site(3, "North yard", status: "Inactive"));
        var refused = await Assert.ThrowsAsync<RecordRefusedException>(() => Sites(db).Update(Site(3, "North yard")));
        Assert.Equal("location_name_taken", refused.Code);
    }

    [Fact]
    public async Task TheTagLink_IsMadeOnce_AndNeverReplaced()
    {
        await using var db = Context();
        var first = (await Sites(db).EnsureNfcTagAsync("A", 1))!.NfcTagKey;
        var again = (await Sites(db).EnsureNfcTagAsync("A", 1))!.NfcTagKey;
        Assert.False(string.IsNullOrEmpty(first));
        Assert.Equal(first, again);
        Assert.Null(await Sites(db).EnsureNfcTagAsync("B", 1));
    }

    private static async Task<int> Refused(Func<Task> one)
    {
        try
        {
            await one();
            return 0;
        }
        catch (RecordRefusedException)
        {
            return 1;
        }
    }

    [PostgresFact]
    public async Task TheSamePersonOrSite_SentManyTimesAtOnce_IsSavedOnce()
    {
        var people = Enumerable.Range(0, 5).Select(_ => Refused(async () =>
        {
            await using var db = Context(slow: true);
            await People(db).Add(new Person { CompanyId = "A", Name = "Bob", Email = "bob@x.com", Status = "Active" });
        }));
        Assert.Equal(4, (await Task.WhenAll(people)).Sum());

        var sites = Enumerable.Range(0, 5).Select(_ => Refused(async () =>
        {
            await using var db = Context(slow: true);
            var site = Site(0, "South gate");
            await Sites(db).Add(site);
        }));
        Assert.Equal(4, (await Task.WhenAll(sites)).Sum());
    }
}
