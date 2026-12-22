using AutoMapper;
using Moq;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.ShiftEvents;

public class OldManualPunchTests
{
    [Fact]
    public async Task AddingAnOldClockIn_DoesNotSayThePersonIsWorkingNow()
    {
        using var w = new WorkedTimeWorld();
        w.Person(5, "Ana");
        w.Punch(5, "clockout", Utc(1, 5, 15), SiteA);
        await w.Db.SaveChangesAsync();
        var people = new Mock<IPeopleService>();
        people.Setup(p => p.GetPersonStatusShiftWork(5)).ReturnsAsync("OffShift");
        var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfiles>()).CreateMapper();

        await new ShiftEventService(w.Db, mapper, people.Object, new CompanySettingsService(w.Db)).CreateShiftEventAsync(new ShiftEventDto
        {
            CompanyId = CompanyId, PersonId = 5, EventType = "clockin", EventDate = Utc(1, 5, 7), EventObject = "{\"manualClockIn\":true}",
        });

        people.Verify(p => p.UpdatePersonStatusShiftWork(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        Assert.Equal(2, w.Db.ShiftEvents.Count());
    }
}
