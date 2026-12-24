using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ShiftWork.Api.Helpers;

/// <summary>
/// Names a refusal's messages in a header, in the order of the body: errors and then warnings, or the one message.
/// A header, because many of these bodies are bare text that older clients read as it is.
/// </summary>
public sealed class ProblemCodeFilter : IResultFilter
{
    public const string HeaderName = "X-Problem-Codes";

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult { StatusCode: >= 400, Value: { } body }) return;

        var codes = Texts(body).Select(ProblemCodes.Of).ToList();
        if (codes.Any(code => code != null))
            context.HttpContext.Response.Headers[HeaderName] = string.Join(",", codes.Select(code => code ?? "?"));
    }

    public void OnResultExecuted(ResultExecutedContext context) { }

    private static IEnumerable<string> Texts(object body)
    {
        if (body is string text) return new[] { text };

        var listed = new[] { "errors", "warnings" }
            .SelectMany(name => Property(body, name) as IEnumerable<string> ?? Enumerable.Empty<string>())
            .ToList();
        if (listed.Count > 0) return listed;
        return Property(body, "message") is string message ? new[] { message } : Array.Empty<string>();
    }

    private static object? Property(object body, string name) => body.GetType().GetProperty(name)?.GetValue(body);
}
