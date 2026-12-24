using System.Security.Claims;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShiftWork.Api.Authorization;
using ShiftWork.Api.Controllers;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;

namespace ShiftWork.Api.Tests.Kiosk;

/// <summary>Each company sets the password of its tablets' admin menu; the server checks it.</summary>
public class KioskAdminPasswordTests : IDisposable
{
    private const string CompanyId = "admin-co";
    private const string Password = "green-ladder-7";
    private readonly ShiftWorkContext _context;
    private readonly KioskAdminPasswordService _sut;

    public KioskAdminPasswordTests()
    {
        _context = new ShiftWorkContext(new DbContextOptionsBuilder<ShiftWorkContext>()
            .UseTestDatabase(Guid.NewGuid().ToString()).Options);
        _sut = new KioskAdminPasswordService(_context, new LoginAttempts(new MemoryCache(new MemoryCacheOptions())));
    }

    public void Dispose() => _context.Dispose();

    private CompanySettings Company(string companyId = CompanyId, string? password = Password)
    {
        var settings = new CompanySettings
        {
            CompanyId = companyId, DefaultTimeZone = "UTC", LastUpdatedBy = "test",
            KioskAdminPasswordHash = password == null ? null : BCrypt.Net.BCrypt.HashPassword(password, 4),
        };
        _context.CompanySettings.Add(settings);
        _context.SaveChanges();
        return settings;
    }

    [Fact]
    public async Task TheCompanyPassword_IsAccepted_AndAnyOtherIsNot()
    {
        Company();

        Assert.Equal(KioskAdminCheck.Ok, await _sut.CheckAsync(CompanyId, Password, "tablet"));
        Assert.Equal(KioskAdminCheck.Wrong, await _sut.CheckAsync(CompanyId, "something-else", "tablet"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("admin123")]
    public async Task WithoutItsOwnPassword_NothingOpensTheMenu(string? stored)
    {
        Company(password: stored);

        Assert.Equal(KioskAdminCheck.NotSet, await _sut.CheckAsync(CompanyId, "admin123", "tablet"));
    }

    [Fact]
    public async Task AnotherCompanysPassword_DoesNotCount()
    {
        Company("other-co");

        Assert.Equal(KioskAdminCheck.NotSet, await _sut.CheckAsync(CompanyId, Password, "tablet"));
    }

    [Fact]
    public async Task AfterTenWrongTries_ThatTabletHasToWait()
    {
        Company();
        for (var i = 0; i < LoginAttempts.Limit; i++) await _sut.CheckAsync(CompanyId, "guess", "tablet");

        Assert.Equal(KioskAdminCheck.TooMany, await _sut.CheckAsync(CompanyId, Password, "tablet"));
        Assert.Equal(KioskAdminCheck.Ok, await _sut.CheckAsync(CompanyId, Password, "other-tablet"));
    }

    [Theory]
    [InlineData("abc12", false)]
    [InlineData("admin123", false)]
    [InlineData("ADMIN123", false)]
    [InlineData("green-ladder-7", true)]
    public void ANewPassword_NeedsSixCharacters_AndCannotBeARetiredOne(string password, bool expected) =>
        Assert.Equal(expected, _sut.IsAcceptable(password));

    private sealed class Counting : KioskAdminPasswordService
    {
        public int Hashings;
        public Counting(ShiftWorkContext db) : base(db, new LoginAttempts(new MemoryCache(new MemoryCacheOptions()))) { }
        protected override bool Matches(string password, string hash)
        {
            Hashings++;
            return base.Matches(password, hash);
        }
    }

    [Fact]
    public async Task ABlockedTry_CostsNoHashing()
    {
        Company();
        var counting = new Counting(_context);
        for (var i = 0; i < LoginAttempts.Limit; i++) await counting.CheckAsync(CompanyId, "guess", "tablet");
        counting.Hashings = 0;

        Assert.Equal(KioskAdminCheck.TooMany, await counting.CheckAsync(CompanyId, "guess", "tablet"));
        Assert.Equal(0, counting.Hashings);
    }

    [Fact]
    public void ReadingTheSettingsAgain_DoesNotHashAgain()
    {
        var hash = Company().KioskAdminPasswordHash;
        var counting = new Counting(_context);

        for (var i = 0; i < 3; i++) Assert.True(counting.IsSet(hash));

        Assert.True(counting.Hashings <= 1);
    }

    [Theory]
    [InlineData("password123")]
    [InlineData("  Password123 ")]
    public void ANewPassword_CannotBeACommonOne(string password) => Assert.False(_sut.IsAcceptable(password));

    [Fact]
    public async Task SpacesAroundThePassword_CountNeitherWhenSavingNorWhenChecking()
    {
        var settings = Company(password: null);
        settings.KioskAdminPasswordHash = _sut.Hash("  green-ladder-7 ");
        _context.SaveChanges();

        Assert.Equal(KioskAdminCheck.Ok, await _sut.CheckAsync(CompanyId, "green-ladder-7", "tablet"));
        Assert.Equal(KioskAdminCheck.Ok, await _sut.CheckAsync(CompanyId, " green-ladder-7  ", "tablet"));
    }

    [Fact]
    public async Task ASecondKeyHeader_DoesNotStartTheCountAgain()
    {
        Company();
        var controller = Kiosk(activatedTablet: true);
        controller.HttpContext.Items[KioskKeyFilter.ActivatedTablet] = 7;
        for (var i = 0; i < LoginAttempts.Limit; i++)
            await controller.OpenTabletAdmin(CompanyId, new AdminPasswordVerificationRequest { Password = "guess" }, _sut);
        controller.HttpContext.Request.Headers[KioskKeyFilter.Header] = new[] { "a-key", "another" };

        var result = await controller.OpenTabletAdmin(CompanyId, new AdminPasswordVerificationRequest { Password = "guess" }, _sut);

        Assert.Equal(429, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task PunchesAreCountedByTheTablet_NotByWhatItsHeadersSay()
    {
        var seen = new List<string?>();
        var kiosk = new Mock<IKioskService>();
        kiosk.Setup(k => k.ClockFromKioskAsync(CompanyId, It.IsAny<KioskClockRequest>()))
            .Callback<string, KioskClockRequest>((_, r) => seen.Add(r.TabletId))
            .ReturnsAsync(new KioskClockResponse());
        var controller = Kiosk(activatedTablet: true, kiosk.Object);
        controller.HttpContext.Items[KioskKeyFilter.ActivatedTablet] = 7;

        await controller.ClockFromKiosk(CompanyId, new KioskClockRequest { PersonId = 1, EventType = "ClockIn" });
        controller.HttpContext.Request.Headers[KioskKeyFilter.Header] = new[] { "a-key", "another" };
        await controller.ClockFromKiosk(CompanyId, new KioskClockRequest { PersonId = 1, EventType = "ClockIn" });

        Assert.Equal(seen[0], seen[1]);
    }

    private static KioskController Kiosk(bool activatedTablet, IKioskService? kiosk = null)
    {
        var settings = new Mock<ICompanySettingsService>();
        var http = new DefaultHttpContext();
        if (activatedTablet)
        {
            http.Request.Headers[KioskKeyFilter.Header] = "a-key";
            http.Items[KioskKeyFilter.ActivatedTablet] = 5;
        }
        return new KioskController(kiosk ?? new Mock<IKioskService>().Object, new ConfigurationBuilder().Build(), settings.Object,
            new Mock<ILocationService>().Object, new Mock<IBulletinService>().Object, new Mock<ISafetyService>().Object,
            NullLogger<KioskController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }

    [Fact]
    public async Task ATabletWithoutItsKey_CannotTryPasswords()
    {
        Company();

        var result = await Kiosk(activatedTablet: false)
            .OpenTabletAdmin(CompanyId, new AdminPasswordVerificationRequest { Password = Password }, _sut);

        Assert.Equal(403, Assert.IsType<ObjectResult>(result).StatusCode);
    }

    [Fact]
    public async Task AnActivatedTablet_OpensTheMenuWithTheCompanyPassword()
    {
        Company();

        var result = await Kiosk(activatedTablet: true)
            .OpenTabletAdmin(CompanyId, new AdminPasswordVerificationRequest { Password = Password }, _sut);

        Assert.Equal(new AdminPasswordResultDto(true, null), Assert.IsType<OkObjectResult>(result).Value);
    }

    [Fact]
    public async Task TheWebCheck_SaysWhenNoPasswordIsSet()
    {
        Company(password: null);
        var controller = Kiosk(activatedTablet: false);
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("user_id", "u1") }, "test"));

        var result = await controller.VerifyAdminPassword(CompanyId, new AdminPasswordVerificationRequest { Password = "admin123" }, _sut);

        Assert.Equal(new AdminPasswordResultDto(false, "not_set"), Assert.IsType<OkObjectResult>(result).Value);
    }

    private CompanySettingsController Settings(CompanySettings stored)
    {
        var service = new Mock<ICompanySettingsService>();
        service.Setup(s => s.GetOrCreateSettings(CompanyId)).ReturnsAsync(stored);
        service.Setup(s => s.GetSettingsByCompanyId(CompanyId)).ReturnsAsync(stored);
        service.Setup(s => s.UpdateSettings(It.IsAny<CompanySettings>())).ReturnsAsync((CompanySettings s) => s);
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();
        return new CompanySettingsController(service.Object, mapper, _sut, new Mock<IBreakRuleService>().Object);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("admin123", false)]
    [InlineData(Password, true)]
    public async Task Settings_SayWhetherTheCompanyHasAPassword(string? stored, bool expected)
    {
        var settings = Company(password: stored);

        var result = await Settings(settings).GetSettings(CompanyId);

        var dto = Assert.IsType<CompanySettingsDto>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(expected, dto.KioskAdminPasswordSet);
        Assert.Null(dto.KioskAdminPassword);
    }

    [Fact]
    public async Task Settings_RefuseAWeakPassword_AndKeepTheOldOne()
    {
        var settings = Company();
        var before = settings.KioskAdminPasswordHash;

        var result = await Settings(settings).UpdateSettings(CompanyId,
            new CompanySettingsDto { CompanyId = CompanyId, KioskAdminPassword = "admin123" });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(before, settings.KioskAdminPasswordHash);
    }
}
