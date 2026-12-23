using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

/// <summary>The server checks the PIN of tablet punches, and keeps the ones it refuses.</summary>
public class KioskPinProofTests : IDisposable
{
    private const string CompanyId = "proof-co";
    private const string RightPin = "1234";
    private const int PinSite = 10;
    private const int OpenSite = 11;
    private readonly ShiftWorkContext _context;
    private readonly KioskService _sut;

    public KioskPinProofTests()
    {
        var options = new DbContextOptionsBuilder<ShiftWorkContext>()
            .UseTestDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new ShiftWorkContext(options);

        var hash = BCrypt.Net.BCrypt.HashPassword(RightPin, 4);
        _context.Persons.Add(new Person { PersonId = 1, CompanyId = CompanyId, Name = "Ana", Email = "a@x.com", Status = "Active", Pin = hash });
        _context.Persons.Add(new Person { PersonId = 2, CompanyId = CompanyId, Name = "Ben", Email = "b@x.com", Status = "Active" });
        _context.Persons.Add(new Person { PersonId = 3, CompanyId = CompanyId, Name = "Cal", Email = "c@x.com", Status = "Active", Pin = hash });
        AddLocation(PinSite, requirePin: true);
        AddLocation(OpenSite, requirePin: false);
        _context.SaveChanges();

        _sut = new KioskService(_context, new Mock<IShiftEventService>().Object);
    }

    public void Dispose() => _context.Dispose();

    private void AddLocation(int id, bool requirePin) =>
        _context.Locations.Add(new Location
        {
            LocationId = id, CompanyId = CompanyId, Name = $"Site {id}", Address = "1 Main",
            City = "", State = "", Country = "US", ZipCode = "00000", GeoCoordinates = "{}",
            RatioMax = 100, Status = "Active", TimeZone = "UTC", RequirePin = requirePin,
        });

    private static KioskClockRequest Request(int personId = 1, int locationId = PinSite, bool activated = true) => new()
    {
        PersonId = personId, EventType = "ClockIn", LocationId = locationId, EventLogId = Guid.NewGuid(),
        EventDate = DateTime.UtcNow.AddHours(-2), KioskDevice = "k1", FromActivatedTablet = activated,
    };

    private async Task<string> SealAsync(Guid eventLogId, int personId, string pin)
    {
        var config = await _sut.GetKioskConfigAsync(CompanyId, PinSite);
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(config!.PinPublicKey!), out _);
        return Convert.ToBase64String(rsa.Encrypt(
            Encoding.UTF8.GetBytes($"{eventLogId}|{personId}|{pin}"), RSAEncryptionPadding.OaepSHA256));
    }

    private async Task<KioskPunchRejectedException> RefusedAsync(KioskClockRequest request) =>
        await Assert.ThrowsAsync<KioskPunchRejectedException>(() => _sut.ClockFromKioskAsync(CompanyId, request));

    private Task<int> EventsAsync() => _context.ShiftEvents.CountAsync();

    [Fact]
    public async Task RightProof_IsAccepted()
    {
        var request = Request();
        request.PinProof = await SealAsync(request.EventLogId!.Value, 1, RightPin);

        await _sut.ClockFromKioskAsync(CompanyId, request);

        Assert.Equal(1, await EventsAsync());
        Assert.Empty(await _context.KioskRefusedPunches.ToListAsync());
    }

    [Fact]
    public async Task ActivatedTablet_WithoutAPin_IsRefused_AndKeptForTheOffice()
    {
        var request = Request();

        var refused = await RefusedAsync(request);

        Assert.Equal(403, refused.StatusCode);
        Assert.Equal("missing_pin", refused.Reason);
        Assert.Equal(0, await EventsAsync());
        var kept = Assert.Single(await _context.KioskRefusedPunches.ToListAsync());
        Assert.Equal(request.EventLogId, kept.EventLogId);
        Assert.Equal(request.EventDate!.Value, kept.EventDate, TimeSpan.FromMilliseconds(1));
    }

    [Theory]
    [InlineData(1, "9999", "wrong_pin")]
    [InlineData(2, "1234", "no_pin")]
    public async Task BadProof_IsRefusedWithItsReason(int personId, string pin, string reason)
    {
        var request = Request(personId);
        request.PinProof = await SealAsync(request.EventLogId!.Value, personId, pin);

        Assert.Equal(reason, (await RefusedAsync(request)).Reason);
        Assert.Equal(0, await EventsAsync());
    }

    [Fact]
    public async Task ProofOfAnotherPunchOrPerson_IsRefused()
    {
        var otherPunch = Request();
        otherPunch.PinProof = await SealAsync(Guid.NewGuid(), 1, RightPin);
        var otherPerson = Request();
        otherPerson.PinProof = await SealAsync(otherPerson.EventLogId!.Value, 3, RightPin);
        var garbage = Request();
        garbage.PinProof = "not-a-proof";

        Assert.Equal("wrong_pin", (await RefusedAsync(otherPunch)).Reason);
        Assert.Equal("wrong_pin", (await RefusedAsync(otherPerson)).Reason);
        Assert.Equal("wrong_pin", (await RefusedAsync(garbage)).Reason);
    }

    [Fact]
    public async Task SiteThatDoesNotAskForAPin_AcceptsThePunch()
    {
        await _sut.ClockFromKioskAsync(CompanyId, Request(locationId: OpenSite));

        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task ClearPinFromAnEarlierBuild_IsStillChecked()
    {
        var right = Request();
        right.Pin = RightPin;
        var wrong = Request();
        wrong.Pin = "0000";

        await _sut.ClockFromKioskAsync(CompanyId, right);

        Assert.Equal("wrong_pin", (await RefusedAsync(wrong)).Reason);
        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task TabletWithoutActivation_BehavesAsBefore_UntilTheCompanyRequiresActivation()
    {
        await _sut.ClockFromKioskAsync(CompanyId, Request(activated: false));
        Assert.Equal(1, await EventsAsync());

        _context.CompanySettings.Add(new CompanySettings { CompanyId = CompanyId, KioskRequireDeviceKey = true });
        await _context.SaveChangesAsync();

        Assert.Equal("missing_pin", (await RefusedAsync(Request(activated: false))).Reason);
    }

    [Fact]
    public async Task RetryOfARefusedPunch_GetsTheSameAnswer_AndIsKeptOnce()
    {
        var request = Request();

        await RefusedAsync(request);
        request.PinProof = await SealAsync(request.EventLogId!.Value, 1, RightPin);

        Assert.Equal("missing_pin", (await RefusedAsync(request)).Reason);
        Assert.Single(await _context.KioskRefusedPunches.ToListAsync());
        Assert.Equal(0, await EventsAsync());
    }

    [Fact]
    public async Task AfterTenWrongPins_FurtherPunchesOfThatPersonAreNotTried()
    {
        for (var i = 0; i < 10; i++)
        {
            var wrong = Request();
            wrong.Pin = "0000";
            await RefusedAsync(wrong);
        }
        var right = Request();
        right.Pin = RightPin;
        var colleague = Request(3);
        colleague.Pin = RightPin;

        Assert.Equal("too_many_attempts", (await RefusedAsync(right)).Reason);
        await _sut.ClockFromKioskAsync(CompanyId, colleague);
        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task PunchTooOldOrForAnUnknownSite_IsAlsoKept()
    {
        var old = Request(locationId: OpenSite);
        old.EventDate = DateTime.UtcNow.AddDays(-8);
        var gone = Request(locationId: 99);
        gone.Pin = RightPin;

        await Assert.ThrowsAsync<ArgumentException>(() => _sut.ClockFromKioskAsync(CompanyId, old));
        await Assert.ThrowsAsync<ArgumentException>(() => _sut.ClockFromKioskAsync(CompanyId, gone));

        var reasons = await _context.KioskRefusedPunches.Select(r => r.Reason).OrderBy(r => r).ToListAsync();
        Assert.Equal(new[] { "too_old", "unknown_site" }, reasons);
    }

    [Fact]
    public async Task Office_SeesOnlyItsOwnRefusedPunches_UntilReviewed()
    {
        await RefusedAsync(Request());

        Assert.Empty(await _sut.GetRefusedPunchesAsync("other-co"));
        var item = Assert.Single(await _sut.GetRefusedPunchesAsync(CompanyId));
        Assert.Equal("Ana", item.PersonName);
        Assert.Equal($"Site {PinSite}", item.LocationName);
        Assert.NotNull(item.LocalTime);

        Assert.False(await _sut.MarkRefusedPunchReviewedAsync("other-co", item.KioskRefusedPunchId));
        Assert.True(await _sut.MarkRefusedPunchReviewedAsync(CompanyId, item.KioskRefusedPunchId));
        Assert.Empty(await _sut.GetRefusedPunchesAsync(CompanyId));
    }

    [Fact]
    public async Task EachCompanyHasItsOwnKey_AndKeepsIt()
    {
        var first = await _sut.GetKioskConfigAsync(CompanyId, PinSite);
        var again = await _sut.GetKioskConfigAsync(CompanyId, OpenSite);

        Assert.NotNull(first!.PinPublicKey);
        Assert.Equal(first.PinPublicKey, again!.PinPublicKey);
        Assert.Equal(CompanyId, Assert.Single(await _context.KioskPinKeys.ToListAsync()).CompanyId);
    }
}
