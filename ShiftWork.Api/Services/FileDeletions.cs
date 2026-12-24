using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;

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
        private readonly string _bucket;
        private readonly IAmazonS3 _s3;
        private readonly TimeProvider _clock;
        private readonly ILogger<FileDeletions> _logger;

        public FileDeletions(ShiftWorkContext db, IAmazonS3 s3, TimeProvider clock, ILogger<FileDeletions> logger, IConfiguration configuration)
        {
            _bucket = PhotoFile.Bucket(configuration);
            _db = db;
            _s3 = s3;
            _clock = clock;
            _logger = logger;
        }

        public async Task RunDueAsync(CancellationToken cancel = default)
        {
            while (await RunBatchAsync(cancel) == AtOnce) { }
        }

        private async Task<int> RunBatchAsync(CancellationToken cancel)
        {
            var now = _clock.GetUtcNow().UtcDateTime;
            var due = await _db.PendingFileDeletions.Where(f => f.NextAttemptAt <= now).OrderBy(f => f.NextAttemptAt).Take(AtOnce).ToListAsync(cancel);
            foreach (var file in due)
            {
                try
                {
                    // Without a bucket it is an address a late punch named, which proves nothing about whose file it is.
                    var (bucket, key) = file.Bucket.Length > 0 ? (file.Bucket, file.Key) : (_bucket, PhotoLinks.KeyOf(file.Key, _bucket));
                    if (key != null && (file.Bucket.Length > 0 || !await IsShownAsync(key, cancel)))
                        await _s3.DeleteObjectAsync(bucket, key, cancel);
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
            return due.Count;
        }

        private async Task<bool> IsShownAsync(string key, CancellationToken cancel)
        {
            var written = Uri.EscapeDataString(key);
            var links = new[]
            {
                _db.ShiftEvents.Where(e => e.PhotoUrl != null).Select(e => e.PhotoUrl!),
                _db.KioskRefusedPunches.Where(r => r.PhotoUrl != null).Select(r => r.PhotoUrl!),
                _db.Persons.Where(p => p.PhotoUrl != null).Select(p => p.PhotoUrl!),
                _db.CompanyUsers.Where(u => u.PhotoURL != null).Select(u => u.PhotoURL!),
                _db.Companies.Where(c => c.LogoUrl != null).Select(c => c.LogoUrl!),
            };
            foreach (var source in links)
                await foreach (var url in source.AsAsyncEnumerable().WithCancellation(cancel))
                    if ((url.Contains(key, StringComparison.Ordinal) || url.Contains(written, StringComparison.Ordinal)) && PhotoLinks.KeyOf(url, _bucket) == key) return true;
            return false;
        }
    }
}
