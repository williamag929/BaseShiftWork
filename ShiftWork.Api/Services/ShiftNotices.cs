using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services
{
    /// <summary>What a person can see of a shift. Times are wall-clock digits.</summary>
    public sealed record ShiftSnapshot(int PersonId, DateTime Start, DateTime End, int? LocationId)
    {
        public static ShiftSnapshot? Of(Schedule? s) =>
            s != null && IsVisible(s.Status) && int.TryParse(s.PersonId, out var id) ? new(id, s.StartDate, s.EndDate, s.LocationId) : null;

        public static ShiftSnapshot? Of(ScheduleShift? s) =>
            s != null && IsVisible(s.Status) && s.PersonId > 0 ? new(s.PersonId, s.StartDate, s.EndDate, s.LocationId) : null;

        public static bool IsVisible(string? status) =>
            string.Equals(status, "published", StringComparison.OrdinalIgnoreCase) || string.Equals(status, "locked", StringComparison.OrdinalIgnoreCase);
    }

    public sealed record ShiftChange(ShiftSnapshot? Before, ShiftSnapshot? After);

    /// <summary>
    /// Collects the changes to published shifts until the manager pauses, so publishing a week is one
    /// notification and not one per shift. Undoing a change before that tells nobody.
    /// </summary>
    public class ShiftNotices
    {
        public static readonly TimeSpan Pause = TimeSpan.FromSeconds(45);
        public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

        private sealed class Batch
        {
            public DateTimeOffset First, Last;
            public readonly Dictionary<string, ShiftChange> Changes = new();
        }

        private readonly Dictionary<string, Batch> _batches = new();
        private readonly TimeProvider _time;

        public ShiftNotices(TimeProvider time) => _time = time;

        /// <param name="key">Identifies the shift, for example "schedule:12".</param>
        public void Track(string? companyId, string key, ShiftSnapshot? before, ShiftSnapshot? after)
        {
            if (string.IsNullOrEmpty(companyId) || before == after) return;
            var now = _time.GetUtcNow();
            lock (_batches)
            {
                if (!_batches.TryGetValue(companyId, out var batch)) _batches[companyId] = batch = new Batch { First = now };
                batch.Last = now;
                var original = batch.Changes.TryGetValue(key, out var earlier) ? earlier.Before : before;
                if (original == after) batch.Changes.Remove(key);
                else batch.Changes[key] = new ShiftChange(original, after);
            }
        }

        /// <summary>
        /// For a change that is not to be told: a notice already waiting for this shift says how it is now,
        /// and nothing is added where none was waiting.
        /// </summary>
        public void Amend(string? companyId, string key, ShiftSnapshot? after)
        {
            if (string.IsNullOrEmpty(companyId)) return;
            lock (_batches)
            {
                if (!_batches.TryGetValue(companyId, out var batch) || !batch.Changes.TryGetValue(key, out var pending)) return;
                if (pending.Before == after) batch.Changes.Remove(key);
                else batch.Changes[key] = pending with { After = after };
            }
        }

        /// <summary>For a change whose people have already been told directly.</summary>
        public void Drop(string companyId, string key)
        {
            lock (_batches)
                if (_batches.TryGetValue(companyId, out var batch)) batch.Changes.Remove(key);
        }

        public IReadOnlyList<(string CompanyId, IReadOnlyList<ShiftChange> Changes)> Take(bool everything = false)
        {
            var now = _time.GetUtcNow();
            lock (_batches)
            {
                var due = _batches.Where(b => everything || now - b.Value.Last >= Pause || now - b.Value.First >= LongestWait).ToList();
                foreach (var batch in due) _batches.Remove(batch.Key);
                return due.Where(b => b.Value.Changes.Count > 0)
                    .Select(b => (b.Key, (IReadOnlyList<ShiftChange>)b.Value.Changes.Values.ToList())).ToList();
            }
        }
    }

    public class ShiftNoticesHostedService : BackgroundService
    {
        private readonly ShiftNotices _notices;
        private readonly IServiceScopeFactory _scopes;
        private readonly TimeProvider _time;
        private readonly ILogger<ShiftNoticesHostedService> _logger;

        public ShiftNoticesHostedService(ShiftNotices notices, IServiceScopeFactory scopes, TimeProvider time, ILogger<ShiftNoticesHostedService> logger)
        {
            _notices = notices;
            _scopes = scopes;
            _time = time;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15), _time);
            while (await timer.WaitForNextTickAsync(stoppingToken)) await SendAsync(everything: false);
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            await base.StopAsync(cancellationToken);
            await SendAsync(everything: true);
        }

        private async Task SendAsync(bool everything)
        {
            foreach (var (companyId, changes) in _notices.Take(everything))
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<PushNotificationService>().NotifyShiftChangesAsync(companyId, changes);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Telling people of company {CompanyId} about their shifts failed.", companyId);
                }
            }
        }
    }
}
