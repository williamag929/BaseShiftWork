using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;

namespace ShiftWork.Api.Services
{
    public interface IFileDeletions
    {
        /// <summary>Removes the files that are waiting. One that fails stays and is tried again later.</summary>
        Task RunDueAsync(CancellationToken cancel = default);
    }

    public class FileDeletions : IFileDeletions
    {
        private const int AtOnce = 100;

        private readonly ShiftWorkContext _db;
        private readonly IAmazonS3 _s3;
        private readonly TimeProvider _clock;
        private readonly ILogger<FileDeletions> _logger;

        public FileDeletions(ShiftWorkContext db, IAmazonS3 s3, TimeProvider clock, ILogger<FileDeletions> logger)
        {
            _db = db;
            _s3 = s3;
            _clock = clock;
            _logger = logger;
        }

        public async Task RunDueAsync(CancellationToken cancel = default)
        {
            var now = _clock.GetUtcNow().UtcDateTime;
            var due = await _db.PendingFileDeletions.Where(f => f.NextAttemptAt <= now).OrderBy(f => f.NextAttemptAt).Take(AtOnce).ToListAsync(cancel);
            foreach (var file in due)
            {
                try
                {
                    await _s3.DeleteObjectAsync(file.Bucket, file.Key, cancel);
                    _db.PendingFileDeletions.Remove(file);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    file.Attempts++;
                    file.NextAttemptAt = now + TimeSpan.FromMinutes(Math.Min(24 * 60, Math.Pow(2, Math.Min(file.Attempts, 11))));
                    // Never the key: it can carry a name.
                    _logger.LogWarning(ex, "A stored file could not be removed, try {Attempt}.", file.Attempts);
                }
                try
                {
                    await _db.SaveChangesAsync(cancel);
                }
                catch (DbUpdateConcurrencyException)
                {
                    _db.Entry(file).State = EntityState.Detached; // another run removed it first
                }
            }
        }
    }
}
