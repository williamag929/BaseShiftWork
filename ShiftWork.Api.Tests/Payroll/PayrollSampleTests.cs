using System.Text;
using ShiftWork.Api.Models;
using ShiftWork.Api.Services;
using ShiftWork.Api.Tests.TestHelpers;
using Xunit;
using static ShiftWork.Api.Tests.TestHelpers.WorkedTimeWorld;

namespace ShiftWork.Api.Tests.Payroll;

/// <summary>The example in Docs/payroll-file.md, made by the server from invented people.</summary>
public class PayrollSampleTests : IDisposable
{
    private const int Ana = 5, Dana = 6, Luis = 7, Marta = 9, Trim = 13;
    private readonly WorkedTimeWorld _w = new();

    public void Dispose() => _w.Dispose();

    private async Task<string> File(PayrollShape shape)
    {
        var file = await _w.Payroll().BuildAsync(CompanyId,
            new PayrollQuery(Day(1, 4), Day(1, 10), shape, null, SiteScope.Everything, true, null));
        var bytes = PayrollCsv.Write(file);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        return Encoding.UTF8.GetString(bytes[3..]);
    }

    private async Task Week()
    {
        _w.Person(Ana, "Ana Ejemplo");
        _w.Person(Dana, "Dana Prueba");
        _w.Person(Luis, "Luis Muestra");
        _w.Person(Marta, "Marta Jefa");
        _w.Db.Persons.Local.Single(p => p.PersonId == Ana).EmployeeNumber = "00042";
        _w.Db.Persons.Local.Single(p => p.PersonId == Luis).EmployeeNumber = "00107";
        _w.Db.Areas.Add(new Area { AreaId = Trim, Name = "Trim", CompanyId = CompanyId, LocationId = SiteA });
        _w.Db.Locations.Local.Single(l => l.LocationId == SiteA).Name = "North Yard";
        _w.Db.Locations.Local.Single(l => l.LocationId == SiteB).Name = "Harbor Street";
        _w.Db.SaveChanges();
        _w.CostCode(1, "07-500", "Roofing", AreaA);
        _w.CostCode(2, "06-200", "Finish carpentry", Trim);
        _w.CostCode(3, "09-900", "Painting", AreaB);

        for (var day = 4; day <= 8; day++)
        {
            _w.Schedule(Ana, Wall(1, day, 7), Wall(1, day, 16, 30), SiteA, day == 8 ? Trim : AreaA);
            _w.Worked(Ana, Utc(1, day, 7), Utc(1, day, 16, 30), SiteA);
            await _w.Approve(Ana, Day(1, day), Marta);
        }
        _w.Worked(Dana, Utc(1, 6, 8), Utc(1, 6, 12, 20), SiteA);
        await _w.Approve(Dana, Day(1, 6), Marta);
        _w.Schedule(Luis, Wall(1, 4, 8), Wall(1, 4, 16), SiteB, AreaB);
        _w.Worked(Luis, Utc(1, 4, 8), Utc(1, 4, 16), SiteB);
        await _w.Approve(Luis, Day(1, 4), Marta);
        _w.Db.TimeOffRequests.Add(new TimeOffRequest
        {
            TimeOffRequestId = 1, CompanyId = CompanyId, PersonId = Luis, Type = "Vacation", Status = "Approved", ApprovedBy = Marta,
            StartDate = Wall(1, 5, 0), EndDate = Wall(1, 5, 0), HoursRequested = 8,
        });
        await _w.Db.SaveChangesAsync();
    }

    private static string Lines(params string[] lines) => string.Join("\r\n", lines) + "\r\n";

    [Fact]
    public async Task ByDay()
    {
        await Week();

        Assert.Equal(Lines(
            "Employee Number,Employee Name,Period Start,Period End,Date,Site,Cost Code,Cost Code Name,Regular Hours,Overtime Hours,Time Off Hours,Time Off Type,Approved By",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-04,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-05,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-06,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-07,North Yard,07-500,Roofing,9.00,0.00,0.00,,Marta Jefa",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,2027-01-08,North Yard,06-200,Finish carpentry,4.00,5.00,0.00,,Marta Jefa",
            ",Dana Prueba,2027-01-04,2027-01-10,2027-01-06,North Yard,,,3.83,0.00,0.00,,Marta Jefa",
            "00107,Luis Muestra,2027-01-04,2027-01-10,2027-01-04,Harbor Street,09-900,Painting,7.50,0.00,0.00,,Marta Jefa",
            "00107,Luis Muestra,2027-01-04,2027-01-10,2027-01-05,,,,0.00,0.00,8.00,Vacation,Marta Jefa"),
            await File(PayrollShape.Day));
    }

    [Fact]
    public async Task Totals()
    {
        await Week();

        Assert.Equal(Lines(
            "Employee Number,Employee Name,Period Start,Period End,Site,Cost Code,Cost Code Name,Regular Hours,Overtime Hours,Time Off Hours,Time Off Type,Approved By",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,North Yard,06-200,Finish carpentry,4.00,5.00,0.00,,Marta Jefa",
            "00042,Ana Ejemplo,2027-01-04,2027-01-10,North Yard,07-500,Roofing,36.00,0.00,0.00,,Marta Jefa",
            ",Dana Prueba,2027-01-04,2027-01-10,North Yard,,,3.83,0.00,0.00,,Marta Jefa",
            "00107,Luis Muestra,2027-01-04,2027-01-10,Harbor Street,09-900,Painting,7.50,0.00,0.00,,Marta Jefa",
            "00107,Luis Muestra,2027-01-04,2027-01-10,,,,0.00,0.00,8.00,Vacation,Marta Jefa"),
            await File(PayrollShape.Totals));
    }
}
