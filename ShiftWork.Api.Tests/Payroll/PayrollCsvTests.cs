using System.Text;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Services;
using Xunit;

namespace ShiftWork.Api.Tests.Payroll;

/// <summary>Columns in English and in a fixed order, so the other system maps them once.</summary>
public class PayrollCsvTests
{
    private static PayrollExportDto File(string shape, params PayrollRowDto[] rows) => new()
    {
        From = new DateOnly(2027, 1, 4), To = new DateOnly(2027, 1, 17), Shape = shape, Rows = rows.ToList(),
    };

    private static PayrollRowDto Row(string number = "00123", string name = "Ana", string site = "Broadway") => new()
    {
        PersonId = 5, EmployeeNumber = number, EmployeeName = name, Date = new DateOnly(2027, 1, 4), Site = site,
        CostCode = "07-500", CostCodeName = "Roofing", RegularHours = 8, OvertimeHours = 1.5m, ApprovedBy = "Bea",
    };

    private static string Text(PayrollExportDto file)
    {
        var bytes = PayrollCsv.Write(file);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
        return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
    }

    [Fact]
    public void ByDay_HasItsColumnsInOrder_AndTheSameInEveryLanguage()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("es-CO");
        try
        {
            Assert.Equal(
                "Employee Number,Employee Name,Period Start,Period End,Date,Site,Cost Code,Cost Code Name,Regular Hours,Overtime Hours,Time Off Hours,Time Off Type,Approved By\r\n"
                + "00123,Ana,2027-01-04,2027-01-17,2027-01-04,Broadway,07-500,Roofing,8.00,1.50,0.00,,Bea\r\n",
                Text(File("day", Row())));
        }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }

    [Fact]
    public void Totals_HasNoDateColumn() => Assert.StartsWith(
        "Employee Number,Employee Name,Period Start,Period End,Site,Cost Code,Cost Code Name,Regular Hours,", Text(File("totals", Row())));

    [Fact]
    public void CommasQuotesAndLineBreaksAreQuoted() =>
        Assert.Contains("\"Diaz, \"\"Cal\"\"\",2027-01-04,2027-01-17,2027-01-04,\"North\r\nyard\"", Text(File("day", Row(name: "Diaz, \"Cal\"", site: "North\r\nyard"))));

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+Ana")]
    [InlineData("-Ana")]
    [InlineData("@Ana")]
    [InlineData("\tAna")]
    public void ANameThatStartsLikeAFormula_IsNeverOne(string name) => Assert.Contains($"00123,'{name},", Text(File("day", Row(name: name))));

    [Theory]
    [InlineData("00123")]
    [InlineData("A-7")]
    public void EmployeeNumbersArriveAsTheyAre(string number) => Assert.Contains($"\r\n{number},Ana,", Text(File("day", Row(number))));

    [Theory]
    [InlineData("Peña & Sons, Inc.", "loqzen-payroll-Pena-Sons-Inc-2027-01-04_2027-01-17-by-day.csv")]
    [InlineData("../\"\r\n", "loqzen-payroll-company-2027-01-04_2027-01-17-by-day.csv")]
    public void TheFileNameHoldsTheCompanyInSafeTextAndThePeriod(string company, string expected) =>
        Assert.Equal(expected, PayrollCsv.FileName(company, new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 17), PayrollShape.Day));
}
