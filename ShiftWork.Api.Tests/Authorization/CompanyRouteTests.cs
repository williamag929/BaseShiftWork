using System.Reflection;
using ShiftWork.Api.Controllers;
using Xunit;

namespace ShiftWork.Api.Tests.Authorization;

public class CompanyRouteTests
{
    /// <summary>
    /// A company that signs up gets a long id. A route that asks for a number refuses it, so nothing behind it works for a new client.
    /// Kiosk questions still store a number; they change together with their column.
    /// </summary>
    [Fact]
    public void EveryRoute_TakesTheIdOfANewCompany()
    {
        var numbers = typeof(CostCodesController).Assembly.GetTypes()
            .Where(t => t.Name.EndsWith("Controller") && !t.Name.StartsWith("Kiosk"))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetParameters().Any(p => p.Name == "companyId" && p.ParameterType != typeof(string)))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}");

        Assert.Empty(numbers);
    }
}
