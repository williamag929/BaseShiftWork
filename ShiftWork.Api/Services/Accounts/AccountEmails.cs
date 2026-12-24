using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    public static class AccountEmailKind
    {
        public const string Verify = "verify";
        public const string Reset = "reset";
        public const string Invite = "invite";
        public const string CreatePassword = "create_password";
        public const string PasswordChanged = "password_changed";
        public const string Locked = "locked";
        public const string SessionReused = "session_reused";
        public const string AlreadyRegistered = "already_registered";
        public const string AccountDeleted = "account_deleted";

        public static readonly string[] All = { Verify, Reset, Invite, CreatePassword, PasswordChanged, Locked, SessionReused, AlreadyRegistered, AccountDeleted };
    }

    public record AccountEmail(string Kind, string To, string Subject, string Body);

    public interface IAccountEmails
    {
        /// <summary>Returns at once. The email goes out in the background, so a slow server never tells who has an account.</summary>
        void Queue(string kind, string to, string name, string? language, string? link = null, string? company = null);

        void Queue(string kind, Account account, string? link = null) => Queue(kind, account.Email!, account.DisplayName, account.PreferredLanguage, link);
    }

    public class AccountEmails : IAccountEmails
    {
        public record Text(string Subject, string Title, string Body, string? Button);

        private static readonly Dictionary<string, Dictionary<string, Text>> Texts = new()
        {
            ["en"] = Load("en"),
            ["es"] = Load("es"),
        };

        private readonly AccountEmailQueue _queue;
        public AccountEmails(AccountEmailQueue queue) => _queue = queue;

        private static Dictionary<string, Text> Load(string language) =>
            JsonSerializer.Deserialize<Dictionary<string, Text>>(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", $"account-emails.{language}.json")),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        public void Queue(string kind, string to, string name, string? language, string? link = null, string? company = null) =>
            _queue.Add(Render(kind, to, name, language, link, company));

        public static AccountEmail Render(string kind, string to, string name, string? language, string? link, string? company)
        {
            var text = Texts[NotificationLocalizer.Normalize(language)][kind];
            string Fill(string s) => s.Replace("{{name}}", WebUtility.HtmlEncode(name)).Replace("{{company}}", WebUtility.HtmlEncode(company ?? "Loqzen"));
            var href = WebUtility.HtmlEncode(link ?? string.Empty);
            var button = link == null ? "" : $"""
                <p style="margin:24px 0"><a href="{href}" style="background:#1d6b64;color:#ffffff;padding:14px 22px;border-radius:8px;text-decoration:none;font-weight:bold">{text.Button}</a></p>
                <p style="font-size:13px;color:#555555;word-break:break-all">{href}</p>
                """;
            var body = $"""
                <div style="font-family:Arial,sans-serif;font-size:16px;line-height:1.5;color:#1f2a29;max-width:560px;margin:0 auto;padding:24px">
                <h1 style="font-size:22px">{text.Title}</h1>
                <p>{Fill(text.Body)}</p>
                {button}
                <p style="font-size:13px;color:#555555">Loqzen</p>
                </div>
                """;
            // A subject is plain text: no HTML entities, and no line breaks that could add headers.
            var subject = text.Subject.Replace("{{company}}", (company ?? "Loqzen").Replace("\r", " ").Replace("\n", " "));
            return new AccountEmail(kind, to, subject, body);
        }
    }

    /// <summary>
    /// Sends in the background and tries again when the mail server fails. It lives in memory: an email waiting
    /// during a restart is lost, and everything with a link can be asked for again.
    /// </summary>
    public class AccountEmailQueue : BackgroundService
    {
        private static readonly TimeSpan[] Retries = { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30) };

        private readonly Channel<(AccountEmail Email, int Try)> _channel = Channel.CreateBounded<(AccountEmail, int)>(
            new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropWrite });
        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _clock;
        private readonly ILogger<AccountEmailQueue> _logger;

        public AccountEmailQueue(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AccountEmailQueue> logger)
        {
            _scopes = scopes;
            _clock = clock;
            _logger = logger;
        }

        public void Add(AccountEmail email) => _channel.Writer.TryWrite((email, 0));

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var (email, attempt) in _channel.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<INotificationService>().SendEmailAsync(email.To, email.Subject, email.Body);
                }
                catch (Exception ex)
                {
                    // Never the body: it carries the link.
                    _logger.LogError(ex, "Account email {Kind} to {To} failed, try {Try}.", email.Kind, email.To, attempt + 1);
                    if (attempt < Retries.Length) _ = AddLaterAsync(email, attempt, stoppingToken);
                }
            }
        }

        private async Task AddLaterAsync(AccountEmail email, int attempt, CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(Retries[attempt], _clock, stoppingToken);
                _channel.Writer.TryWrite((email, attempt + 1));
            }
            catch (OperationCanceledException)
            {
            }
        }
    }
}
