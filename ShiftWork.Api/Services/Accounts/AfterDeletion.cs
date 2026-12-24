using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Models;

namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>Wakes the maintenance worker: there is something to do now.</summary>
    public sealed class MaintenanceSignal
    {
        private readonly SemaphoreSlim _wake = new(0, 1);

        public void Wake()
        {
            try { _wake.Release(); }
            catch (SemaphoreFullException) { } // it is going to run anyway
        }

        public Task WaitAsync(TimeSpan longest, CancellationToken cancel) => _wake.WaitAsync(longest, cancel);
    }

    public interface IAfterDeletion
    {
        /// <summary>
        /// What deleting an account leaves to do: telling the administrators and removing files. Both are written
        /// down with the deletion, so a restart loses neither.
        /// </summary>
        Task RunDueAsync(CancellationToken cancel = default);
    }

    public class AfterDeletion : IAfterDeletion
    {
        public const int MaxAttempts = 5;

        private readonly ShiftWorkContext _db;
        private readonly IDepartureNotices _notices;
        private readonly IFileDeletions _files;
        private readonly TimeProvider _clock;
        private readonly ILogger<AfterDeletion> _logger;

        public AfterDeletion(ShiftWorkContext db, IDepartureNotices notices, IFileDeletions files, TimeProvider clock, ILogger<AfterDeletion> logger)
        {
            _db = db;
            _notices = notices;
            _files = files;
            _clock = clock;
            _logger = logger;
        }

        public async Task RunDueAsync(CancellationToken cancel = default)
        {
            var now = _clock.GetUtcNow().UtcDateTime;
            var due = await _db.PendingDepartureNotices.AsNoTracking().Where(n => n.NextAttemptAt <= now)
                .OrderBy(n => n.PendingDepartureNoticeId).ToListAsync(cancel);
            foreach (var notice in due)
            {
                try
                {
                    await TellAsync(notice, now, cancel);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Could not tell the administrators of {CompanyId} that somebody left.", notice.CompanyId);
                }
            }
            await _files.RunDueAsync(cancel);
        }

        private async Task TellAsync(PendingDepartureNotice notice, DateTime now, CancellationToken cancel)
        {
            var row = _db.PendingDepartureNotices.Where(n => n.PendingDepartureNoticeId == notice.PendingDepartureNoticeId);
            // Claimed before it is sent: another server reading the same row must not send it too. It also
            // counts the try, so one that keeps failing ends.
            var tries = notice.Attempts + 1;
            var next = now + TimeSpan.FromMinutes(Math.Pow(5, tries));
            if (await row.Where(n => n.Attempts == notice.Attempts)
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.Attempts, tries).SetProperty(n => n.NextAttemptAt, next), cancel) != 1) return;
            try
            {
                await _notices.TellAsync(new[] { new Departure(notice.CompanyId, notice.Name) });
            }
            catch when (tries >= MaxAttempts)
            {
                await row.ExecuteDeleteAsync(cancel);
                throw;
            }
            await row.ExecuteDeleteAsync(cancel);
        }
    }
}
