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
