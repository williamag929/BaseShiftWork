using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using ShiftWork.Api.Helpers;
using Xunit;

namespace ShiftWork.Api.Tests.Problems;

/// <summary>A stable code travels beside the English text, so the web and the phone can say it in the person's language.</summary>
public class ProblemCodeTests
{
    [Theory]
    [InlineData("This shift overlaps with an existing shift", "overlap")]
    [InlineData("Requires at least 8 hours between shifts", "min_rest:8")]
    [InlineData("Would exceed maximum daily hours of 12", "max_daily:12")]
    [InlineData("Would exceed maximum weekly hours of 40", "max_weekly:40")]
    [InlineData("Would exceed maximum consecutive work days of 6", "max_consecutive:6")]
    [InlineData("This shift was already covered.", "already_covered")]
    [InlineData("This shift has already ended.", "shift_ended")]
    [InlineData("This person has approved time off.", "person_time_off")]
    [InlineData("Request is already Approved", "request_closed")]
    [InlineData("Request is Denied, not Approved.", "request_closed")]
    [InlineData("This time off request overlaps with an existing approved request.", "time_off_overlap")]
    [InlineData("This person already has approved time off on those days.", "time_off_taken")]
    [InlineData("The last day is before the first day.", "dates_backwards")]
    [InlineData("This report is already approved.", "report_approved")]
    [InlineData("Employee must have an email address to receive app invite.", "invite_needs_email")]
    [InlineData("This person has not accepted their invitation yet. They must log in before a role can be assigned.", "invite_not_accepted")]
    [InlineData("This punch is already recorded.", "punch_recorded")]
    public void Each_message_people_meet_has_a_code(string text, string code) => Assert.Equal(code, ProblemCodes.Of(text));

    [Theory]
    [InlineData("Npgsql: connection refused")]
    [InlineData("Requires at least many hours between shifts")]
    [InlineData("")]
    public void Other_text_has_none(string text) => Assert.Null(ProblemCodes.Of(text));

    private static string? Header(int status, object body)
    {
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var result = new ObjectResult(body) { StatusCode = status };
        var context = new ResultExecutingContext(action, new List<IFilterMetadata>(), result, controller: new object());
        new ProblemCodeFilter().OnResultExecuting(context);
        Assert.Same(body, ((ObjectResult)context.Result).Value);
        return action.HttpContext.Response.Headers.TryGetValue(ProblemCodeFilter.HeaderName, out var codes) ? codes.ToString() : null;
    }

    [Fact]
    public void A_text_body_is_left_as_it_was_and_gets_its_code()
        => Assert.Equal("shift_ended", Header(409, "This shift has already ended."));

    [Fact]
    public void Errors_come_first_then_warnings_and_an_unknown_one_keeps_its_place()
        => Assert.Equal("overlap,?,max_weekly:40", Header(400, new
        {
            errors = new[] { "This shift overlaps with an existing shift", "Something new" },
            warnings = new[] { "Would exceed maximum weekly hours of 40" },
        }));

    [Fact]
    public void A_message_beside_its_errors_is_not_said_twice()
        => Assert.Equal("already_covered", Header(409, new { code = (string?)null, message = "This shift was already covered.", errors = new[] { "This shift was already covered." }, warnings = Array.Empty<string>() }));

    [Fact]
    public void A_lone_message_gets_its_code()
        => Assert.Equal("report_approved", Header(409, new { message = "This report is already approved." }));

    [Fact]
    public void A_success_or_an_unknown_text_gets_no_header()
    {
        Assert.Null(Header(200, "This shift has already ended."));
        Assert.Null(Header(500, "An internal server error occurred."));
    }
}
