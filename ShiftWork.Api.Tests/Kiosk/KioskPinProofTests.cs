using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Moq;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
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
    private readonly DbContextOptions<ShiftWorkContext> _options;
    private readonly ShiftWorkContext _context;
    private readonly KioskService _sut;

    public KioskPinProofTests()
    {
        _options = new DbContextOptionsBuilder<ShiftWorkContext>()
            .UseTestDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new ShiftWorkContext(_options);

        var hash = BCrypt.Net.BCrypt.HashPassword(RightPin, 4);
        _context.Persons.Add(new Person { PersonId = 1, CompanyId = CompanyId, Name = "Ana", Email = "a@x.com", Status = "Active", Pin = hash });
        _context.Persons.Add(new Person { PersonId = 2, CompanyId = CompanyId, Name = "Ben", Email = "b@x.com", Status = "Active" });
        _context.Persons.Add(new Person { PersonId = 3, CompanyId = CompanyId, Name = "Cal", Email = "c@x.com", Status = "Active", Pin = hash });
        AddLocation(PinSite, requirePin: true);
        AddLocation(OpenSite, requirePin: false);
        _context.SaveChanges();

        _sut = Service(_context);
    }

    private readonly KioskSecretBox _box = new("a-test-secret-that-is-long-enough-000000");

    private KioskService Service(ShiftWorkContext context, KioskSecretBox? box = null) =>
        new(context, new Mock<IShiftEventService>().Object, null, box ?? _box);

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

    private Task<string> SealAsync(KioskClockRequest r, string pin) =>
        SealAsync(r.EventLogId!.Value, r.PersonId, pin, r.EventType, r.EventDate!.Value, r.LocationId);

    private async Task<string> SealAsync(Guid eventLogId, int personId, string pin, string type, DateTime at, int? site)
    {
        var config = await _sut.GetKioskConfigAsync(CompanyId, PinSite);
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(config!.PinPublicKey!), out _);
        return Convert.ToBase64String(rsa.Encrypt(
            Encoding.UTF8.GetBytes($"{eventLogId}|{personId}|{type}|{at:yyyy-MM-ddTHH:mm:ss.fffZ}|{site}|{pin}"),
            RSAEncryptionPadding.OaepSHA256));
    }

    private async Task<KioskClockRequest> SealedAsync(string pin, int personId = 1)
    {
        var request = Request(personId);
        request.PinProof = await SealAsync(request, pin);
        return request;
    }

    /// <summary>Why the office is told a punch was held; the tablet is told nothing of it.</summary>
    private async Task<string> HeldAsync(KioskClockRequest request)
    {
        var refused = await RefusedAsync(request);
        Assert.Equal(403, refused.StatusCode);
        Assert.Equal("not_accepted", refused.Reason);
        return (await _context.KioskRefusedPunches.SingleAsync(r => r.EventLogId == request.EventLogId)).Reason;
    }

    private async Task<KioskPunchRejectedException> RefusedAsync(KioskClockRequest request) =>
        await Assert.ThrowsAsync<KioskPunchRejectedException>(() => _sut.ClockFromKioskAsync(CompanyId, request));

    private Task<int> EventsAsync() => _context.ShiftEvents.CountAsync();

    [Fact]
    public async Task Config_SaysWhetherTheSiteHasAnNfcTag()
    {
        (await _context.Locations.SingleAsync(l => l.LocationId == PinSite)).NfcTagKey = "tag-key";
        await _context.SaveChangesAsync();

        Assert.True((await _sut.GetKioskConfigAsync(CompanyId, PinSite))!.HasNfcTag);
        Assert.False((await _sut.GetKioskConfigAsync(CompanyId, OpenSite))!.HasNfcTag);
    }

    [Fact]
    public async Task RightProof_IsAccepted()
    {
        await _sut.ClockFromKioskAsync(CompanyId, await SealedAsync(RightPin));

        Assert.Equal(1, await EventsAsync());
        Assert.Empty(await _context.KioskRefusedPunches.ToListAsync());
    }

    [Fact]
    public async Task ActivatedTablet_WithoutAPin_IsRefused_AndKeptForTheOffice()
    {
        var request = Request();

        Assert.Equal("missing_pin", await HeldAsync(request));

        Assert.Equal(0, await EventsAsync());
        var kept = Assert.Single(await _context.KioskRefusedPunches.ToListAsync());
        Assert.Equal(request.EventDate!.Value, kept.EventDate, TimeSpan.FromMilliseconds(1));
    }

    [Theory]
    [InlineData(1, "9999", "wrong_pin")]
    [InlineData(2, "1234", "no_pin")]
    public async Task BadPin_IsHeld_AndTheTabletCannotTellWhy(int personId, string pin, string stored)
    {
        Assert.Equal(stored, await HeldAsync(await SealedAsync(pin, personId)));
        Assert.Equal(0, await EventsAsync());
    }

    [Theory]
    [InlineData("punch")]
    [InlineData("person")]
    [InlineData("type")]
    [InlineData("time")]
    [InlineData("site")]
    [InlineData("garbage")]
    public async Task ProofThatIsNotForThisPunch_GoesToTheOffice(string changed)
    {
        var request = Request();
        var id = request.EventLogId!.Value;
        var at = request.EventDate!.Value;
        request.PinProof = changed == "garbage" ? "not-a-proof" : await SealAsync(
            changed == "punch" ? Guid.NewGuid() : id, changed == "person" ? 3 : 1, RightPin,
            changed == "type" ? "ClockOut" : "ClockIn", changed == "time" ? at.AddHours(-1) : at,
            changed == "site" ? OpenSite : PinSite);

        Assert.Equal("unverifiable", await HeldAsync(request));
        Assert.Equal(0, await EventsAsync());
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

        Assert.Equal("wrong_pin", await HeldAsync(wrong));
        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task TabletWithoutActivation_BehavesAsBefore_UntilTheCompanyRequiresActivation()
    {
        await _sut.ClockFromKioskAsync(CompanyId, Request(activated: false));
        Assert.Equal(1, await EventsAsync());

        _context.CompanySettings.Add(new CompanySettings { CompanyId = CompanyId, KioskRequireDeviceKey = true });
        await _context.SaveChangesAsync();

        Assert.Equal("missing_pin", await HeldAsync(Request(activated: false)));
    }

    [Fact]
    public async Task RetryOfARefusedPunch_GetsTheSameAnswer_AndIsKeptOnce()
    {
        var request = Request();

        await RefusedAsync(request);
        request.PinProof = await SealAsync(request, RightPin);

        Assert.Equal("missing_pin", await HeldAsync(request));
        Assert.Single(await _context.KioskRefusedPunches.ToListAsync());
        Assert.Equal(0, await EventsAsync());
    }

    private async Task GuessAsync(int times, TimeSpan? tappedAgo = null, string tablet = "t1")
    {
        for (var i = 0; i < times; i++)
        {
            var wrong = Request();
            wrong.Pin = "0000";
            wrong.TabletId = tablet;
            wrong.EventDate = tappedAgo is { } ago ? DateTime.UtcNow - ago - TimeSpan.FromHours(i) : DateTime.UtcNow;
            await RefusedAsync(wrong);
        }
    }

    private async Task<KioskClockRequest> HonestAsync(string tablet = "t1", TimeSpan? tappedAgo = null)
    {
        var right = Request();
        right.TabletId = tablet;
        right.EventDate = DateTime.UtcNow - (tappedAgo ?? TimeSpan.Zero);
        right.PinProof = await SealAsync(right, RightPin);
        return right;
    }

    [Fact]
    public async Task AfterTenWrongPins_ThePersonOnThatTabletWaits_AndNothingIsLost()
    {
        await GuessAsync(10);
        var right = await HonestAsync();

        var wait = await RefusedAsync(right);

        Assert.Equal(429, wait.StatusCode);
        Assert.True(wait.RetryAfter > TimeSpan.Zero);
        Assert.Equal(10, await _context.KioskRefusedPunches.CountAsync());
        foreach (var row in _context.KioskRefusedPunches) row.RecordedAt = row.RecordedAt.AddMinutes(-16);
        await _context.SaveChangesAsync();
        await _sut.ClockFromKioskAsync(CompanyId, right);
        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task WrongPinsOnAnotherTablet_DoNotMakeAnybodyWait()
    {
        await GuessAsync(10);

        await _sut.ClockFromKioskAsync(CompanyId, await HonestAsync("t2"));

        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task SavedOfflineGuesses_DoNotCountAgainstLaterPunches()
    {
        await GuessAsync(12, tappedAgo: TimeSpan.FromHours(3));

        await _sut.ClockFromKioskAsync(CompanyId, await HonestAsync());

        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task GuessingSpreadOverTime_IsStillLimitedPerDay()
    {
        await GuessAsync(50, tappedAgo: TimeSpan.FromHours(1));

        Assert.Equal(429, (await RefusedAsync(await HonestAsync())).StatusCode);
    }

    [Fact]
    public async Task SimultaneousGuesses_CannotPassTheLimit()
    {
        // Only a real database has two requests at once.
        if (TestDatabase.Server == null) return;

        var statuses = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => Task.Run(async () =>
        {
            using var context = new ShiftWorkContext(_options);
            var wrong = Request();
            wrong.Pin = "0000";
            return (await Assert.ThrowsAsync<KioskPunchRejectedException>(
                () => Service(context).ClockFromKioskAsync(CompanyId, wrong))).StatusCode;
        })));

        Assert.Equal(10, statuses.Count(s => s == 403));
        Assert.Equal(15, statuses.Count(s => s == 429));
        Assert.Equal(10, await _context.KioskRefusedPunches.CountAsync());
    }

    [Fact]
    public async Task APinAskedForAfterTheTap_DoesNotRefuseThePunch()
    {
        var site = await _context.Locations.SingleAsync(l => l.LocationId == OpenSite);
        var request = Request(locationId: OpenSite);
        site.RequirePin = true;
        await _context.SaveChangesAsync();

        await _sut.ClockFromKioskAsync(CompanyId, request);

        Assert.Equal(1, await EventsAsync());
    }

    [Fact]
    public async Task APinChangedAfterTheTap_GoesToTheOffice_NotAsAWrongPin()
    {
        var request = await SealedAsync(RightPin);
        var ana = await _context.Persons.SingleAsync(p => p.PersonId == 1);
        ana.Pin = BCrypt.Net.BCrypt.HashPassword("5678", 4);
        await _context.SaveChangesAsync();

        Assert.Equal("pin_changed", await HeldAsync(request));
    }

    [Fact]
    public async Task PunchTooOldOrFromTheFutureOrForAnUnknownSite_IsAlsoKept()
    {
        var old = Request(locationId: OpenSite);
        old.EventDate = DateTime.UtcNow.AddDays(-8);
        var ahead = Request(locationId: OpenSite);
        ahead.EventDate = DateTime.UtcNow.AddHours(3);
        var gone = Request(locationId: 99);
        gone.Pin = RightPin;

        Assert.Equal("too_old", await HeldAsync(old));
        Assert.Equal("future", await HeldAsync(ahead));
        Assert.Equal("unknown_site", await HeldAsync(gone));
    }

    [Fact]
    public async Task ThePrivateKey_IsNotStoredInTheClear()
    {
        await _sut.GetKioskConfigAsync(CompanyId, PinSite);

        var stored = (await _context.KioskPinKeys.AsNoTracking().SingleAsync()).PrivateKey;

        Assert.StartsWith("v1:", stored);
        using var rsa = RSA.Create();
        Assert.ThrowsAny<Exception>(() => rsa.ImportPkcs8PrivateKey(Convert.FromBase64String(stored[3..]), out _));
    }

    [Fact]
    public async Task AKeyThatCanNoLongerBeOpened_IsReplaced_AndThePunchGoesToTheOffice()
    {
        var request = await SealedAsync(RightPin);
        var before = (await _sut.GetKioskConfigAsync(CompanyId, PinSite))!.PinPublicKey;
        var rotated = Service(_context, new KioskSecretBox("another-secret-that-is-long-enough-1111"));

        await Assert.ThrowsAsync<KioskPunchRejectedException>(() => rotated.ClockFromKioskAsync(CompanyId, request));

        Assert.Equal("unverifiable", (await _context.KioskRefusedPunches.SingleAsync()).Reason);
        Assert.NotEqual(before, (await rotated.GetKioskConfigAsync(CompanyId, PinSite))!.PinPublicKey);
    }

    [Fact]
    public async Task TheList_IsPaged()
    {
        for (var i = 0; i < 25; i++) await RefusedAsync(Request());

        var first = await _sut.GetRefusedPunchesAsync(CompanyId);
        var second = await _sut.GetRefusedPunchesAsync(CompanyId, page: 2);

        Assert.Equal((20, 25, 5), (first.Items.Count, first.Total, second.Items.Count));
    }

    [Fact]
    public async Task Office_SeesOnlyItsOwnRefusedPunches_UntilReviewed()
    {
        await RefusedAsync(Request());

        Assert.Empty((await _sut.GetRefusedPunchesAsync("other-co")).Items);
        var item = Assert.Single((await _sut.GetRefusedPunchesAsync(CompanyId)).Items);
        Assert.Equal("Ana", item.PersonName);
        Assert.Equal($"Site {PinSite}", item.LocationName);
        Assert.NotNull(item.LocalTime);

        Assert.False(await _sut.MarkRefusedPunchReviewedAsync("other-co", item.KioskRefusedPunchId));
        Assert.True(await _sut.MarkRefusedPunchReviewedAsync(CompanyId, item.KioskRefusedPunchId));
        Assert.Empty((await _sut.GetRefusedPunchesAsync(CompanyId)).Items);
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
