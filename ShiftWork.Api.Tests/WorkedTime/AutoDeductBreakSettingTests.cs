using System.ComponentModel.DataAnnotations;
using AutoMapper;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using Xunit;

namespace ShiftWork.Api.Tests.WorkedTime;

public class AutoDeductBreakSettingTests
{
    private static readonly IMapper Mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();

    [Fact]
    public void ClientWithoutTheField_KeepsTheStoredValue()
    {
        var stored = new CompanySettings { CompanyId = "1", AutoDeductBreakMinutes = 45 };
        Mapper.Map(new CompanySettingsDto { CompanyId = "1" }, stored);
        Assert.Equal(45, stored.AutoDeductBreakMinutes);
    }

    [Fact]
    public void ThePayPeriodStart_CanBeSetAndCleared()
    {
        var day = new DateOnly(2027, 1, 4);
        var stored = new CompanySettings { CompanyId = "1" };
        Mapper.Map(new CompanySettingsDto { CompanyId = "1", PayPeriodStart = day }, stored);
        Assert.Equal(day, stored.PayPeriodStart);
        Mapper.Map(new CompanySettingsDto { CompanyId = "1" }, stored);
        Assert.Null(stored.PayPeriodStart);
    }

    [Fact]
    public void TheReminderMinutes_AreKeptWhenMissing_AndCanBeTurnedOff()
    {
        var stored = new CompanySettings { CompanyId = "1", ClockReminderMinutes = 15 };
        Mapper.Map(new CompanySettingsDto { CompanyId = "1" }, stored);
        Assert.Equal(15, stored.ClockReminderMinutes);
        Mapper.Map(new CompanySettingsDto { CompanyId = "1", ClockReminderMinutes = 0 }, stored);
        Assert.Equal(0, stored.ClockReminderMinutes);
    }

    [Fact]
    public void ANewCompany_HasAWeeklyLimitAndNoDailyOne()
    {
        var settings = new CompanySettings();
        Assert.Equal((0m, 40m), (settings.DailyOvertimeThreshold, settings.WeeklyOvertimeThreshold));
    }

    [Fact]
    public void Zero_IsAValueAndIsSaved()
    {
        var stored = new CompanySettings { CompanyId = "1" };
        Mapper.Map(new CompanySettingsDto { CompanyId = "1", AutoDeductBreakMinutes = 0 }, stored);
        Assert.Equal(0, stored.AutoDeductBreakMinutes);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void OnlyZeroTo120_IsAccepted(int minutes, bool valid)
    {
        var dto = new CompanySettingsDto { AutoDeductBreakMinutes = minutes };
        Assert.Equal(valid, Validator.TryValidateProperty(minutes, new ValidationContext(dto) { MemberName = nameof(dto.AutoDeductBreakMinutes) }, null));
    }
}
