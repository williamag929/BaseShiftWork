using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Amazon.S3;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Data;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Models;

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
            // The storage key, and whether it is a photo that another record may still show. Without a bucket the
            // row is an address a late punch named, which proves nothing about whose file it is.
            (string Bucket, string? Key, bool Photo) Read(PendingFileDeletion file)
            {
                if (file.Bucket.Length == 0) return (_bucket, PhotoLinks.KeyOf(file.Key, _bucket), true);
                return (file.Bucket, file.Key, file.Bucket == _bucket && !file.Key.Contains('/'));
            }
            var shown = await ShownAsync(due.Select(Read).Where(f => f.Photo && f.Key != null).Select(f => f.Key!).ToHashSet(StringComparer.Ordinal), cancel);
            foreach (var file in due)
            {
                try
                {
                    var (bucket, key, photo) = Read(file);
                    if (key != null && !(photo && shown.Contains(key)))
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

        /// <summary>Which of these photos some record still shows, in any company.</summary>
        private async Task<HashSet<string>> ShownAsync(HashSet<string> keys, CancellationToken cancel)
        {
            var shown = new HashSet<string>(StringComparer.Ordinal);
            if (keys.Count == 0) return shown;
            // The database narrows the links down to those that name one of the keys, as written or escaped.
            var patterns = keys.SelectMany(k => new[] { k, Uri.EscapeDataString(k) }).Distinct()
                .Select(k => "%" + k.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%").ToArray();
            var sources = _db.Database.IsNpgsql()
                ? new[] { ("ShiftEvents", "PhotoUrl"), ("KioskRefusedPunches", "PhotoUrl"), ("People", "PhotoUrl"), ("CompanyUsers", "PhotoURL"), ("Companies", "LogoUrl") }
                    .Select(t => _db.Database.SqlQueryRaw<string>($"SELECT \"{t.Item2}\" AS \"Value\" FROM \"{t.Item1}\" WHERE \"{t.Item2}\" COLLATE \"C\" LIKE ANY ({{0}})", new object[] { patterns }))
                : new[]
                {
                    _db.ShiftEvents.Where(e => e.PhotoUrl != null).Select(e => e.PhotoUrl!),
                    _db.KioskRefusedPunches.Where(r => r.PhotoUrl != null).Select(r => r.PhotoUrl!),
                    _db.Persons.Where(p => p.PhotoUrl != null).Select(p => p.PhotoUrl!),
                    _db.CompanyUsers.Where(u => u.PhotoURL != null).Select(u => u.PhotoURL!),
                    _db.Companies.Where(c => c.LogoUrl != null).Select(c => c.LogoUrl!),
                };
            foreach (var source in sources)
                await foreach (var url in source.AsAsyncEnumerable().WithCancellation(cancel))
                    if (PhotoLinks.KeyOf(url, _bucket) is { } key && keys.Contains(key)) shown.Add(key);
            return shown;
        }
    }
}
