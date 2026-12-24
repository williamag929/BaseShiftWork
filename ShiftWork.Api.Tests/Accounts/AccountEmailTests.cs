using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using Xunit;

namespace ShiftWork.Api.Tests.Accounts;

public class AccountEmailTests
{
    public static IEnumerable<object[]> Kinds() => AccountEmailKind.All.SelectMany(k => new[] { new object[] { k, "en" }, new object[] { k, "es" } });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryKind_HasEnglishAndSpanish(string kind, string language)
    {
        var link = kind is AccountEmailKind.PasswordChanged or AccountEmailKind.Locked or AccountEmailKind.SessionReused or AccountEmailKind.AccountDeleted ? null : "https://app.loqzen.com/x?token=abc";
        var email = AccountEmails.Render(kind, "ana@x.com", "Ana", language, link, "Techos");
        Assert.NotEmpty(email.Subject);
        Assert.DoesNotContain("{{", email.Subject + email.Body);
        Assert.Contains(language == "es" ? "Hola Ana" : "Hi Ana", email.Body);
        Assert.Equal(link != null, email.Body.Contains("href=\"https://app.loqzen.com/x?token=abc\""));
        Assert.DoesNotContain("></a>", email.Body);
    }

    [Fact]
    public void Names_AreEscaped_AndCannotAddHeaders()
    {
        var email = AccountEmails.Render(AccountEmailKind.Invite, "ana@x.com", "<b>Ana</b>", "es-MX", "https://x", "A&B\r\nBcc: all@x.com");
        Assert.Contains("&lt;b&gt;Ana&lt;/b&gt;", email.Body);
        Assert.DoesNotContain("\n", email.Subject);
        Assert.StartsWith("A&B", email.Subject);
    }

    [Fact]
    public async Task MailServerDown_DoesNotStopTheCaller_AndTriesAgain_WithoutLoggingTheLink()
    {
        var clock = new FakeTimeProvider();
        var sent = new List<string>();
        var fail = true;
        var server = new Mock<INotificationService>();
        server.Setup(s => s.SendEmailAsync(It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string? to, string _, string _) => { if (fail) throw new InvalidOperationException("down"); sent.Add(to!); return Task.CompletedTask; });
        var log = new Mock<ILogger<AccountEmailQueue>>();
        using var services = new ServiceCollection().AddSingleton(server.Object).BuildServiceProvider();
        using var queue = new AccountEmailQueue(services.GetRequiredService<IServiceScopeFactory>(), clock, log.Object);
        await queue.StartAsync(default);

        new AccountEmails(queue).Queue(AccountEmailKind.Reset, "ana@x.com", "Ana", "es", "https://x?token=SECRET");
        await Until(() => log.Invocations.Any(i => i.Method.Name == "Log"));
        Assert.Empty(sent);
        fail = false;
        await Until(() => { clock.Advance(TimeSpan.FromMinutes(1)); return sent.Count == 1; });
        Assert.Equal("ana@x.com", sent.Single());
        Assert.DoesNotContain("SECRET", string.Join(" ", log.Invocations.Where(i => i.Method.Name == "Log").Select(i => i.Arguments[2] + " " + i.Arguments[3])));
        await queue.StopAsync(default);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(20);
        Assert.True(done());
    }
}
