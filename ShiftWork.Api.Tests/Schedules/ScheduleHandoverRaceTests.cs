using Microsoft.Extensions.Logging.Abstractions;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Schedules;

/// <summary>A shift edited or deleted while somebody is taking it.</summary>
public sealed class ScheduleHandoverRaceTests : IDisposable
{
    private readonly WorkedTimeWorld _w = new();
    private readonly int _shift;

    public ScheduleHandoverRaceTests()
    {
        _w.Person(5, "Ana");
        _w.Person(6, "Luis");
        var shift = _w.Schedule(5, Wall(2, 10, 7), Wall(2, 10, 15), SiteA);
        _w.Db.SaveChanges();
        _shift = shift.ScheduleId;
        _w.Db.ChangeTracker.Clear();
    }

    public void Dispose() => _w.Dispose();

    [Theory]
    [InlineData("edit")]
    [InlineData("delete")]
    [InlineData("void")]
    public async Task WhatWasReadBeforeSomebodyTookItIsNotWrittenOverIt(string what)
    {
        await using var mine = _w.NewContext();
        var service = new ScheduleService(mine, NullLogger<ScheduleService>.Instance, new ShiftNotices(_w.Clock));
        var read = await service.Get(CompanyId, _shift);
        var edit = (ShiftWork.Api.Models.Schedule)mine.Entry(read).CurrentValues.ToObject();
        edit.Description = "note";

        await using (var theirs = _w.NewContext())
        {
            theirs.Schedules.Single(s => s.ScheduleId == _shift).PersonId = "6";
            await theirs.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<ShiftMovedException>(async () =>
        {
            if (what == "edit") await service.Update(edit);
            else if (what == "delete") await service.Delete(CompanyId, _shift);
            else await service.VoidSchedule(CompanyId, _shift, "9");
        });

        await using var check = _w.NewContext();
        var now = check.Schedules.Single(s => s.ScheduleId == _shift);
        Assert.Equal(("6", "published"), (now.PersonId, now.Status.ToLowerInvariant()));
    }
}
