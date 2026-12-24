using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;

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
        private readonly ShiftWorkContext _db;
        private readonly IDepartureNotices _notices;
        private readonly IFileDeletions _files;

        public AfterDeletion(ShiftWorkContext db, IDepartureNotices notices, IFileDeletions files)
        {
            _db = db;
            _notices = notices;
            _files = files;
        }

        public async Task RunDueAsync(CancellationToken cancel = default)
        {
            var waiting = await _db.PendingDepartureNotices.AsNoTracking().OrderBy(n => n.PendingDepartureNoticeId).ToListAsync(cancel);
            foreach (var notice in waiting)
            {
                await _notices.TellAsync(new[] { new Departure(notice.CompanyId, notice.Name) });
                _db.PendingDepartureNotices.Remove(notice);
                await _db.SaveChangesAsync(cancel);
            }
            await _files.RunDueAsync(cancel);
        }
    }
}
