using System;
using System.Threading.Tasks;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Helpers;

namespace ShiftWork.Api.Services
{
    /// <param name="Key">Where the photo was stored; null when it was not.</param>
    public record StoredPhoto(string? Key, int StatusCode = 200, string? Error = null);

    public interface IReportPhotoStore
    {
        Task<StoredPhoto> SaveAsync(string companyId, Guid reportId, IFormFile? file);

        Task DeleteAsync(string? key);

        /// <summary>A link that opens a stored photo for an hour. Empty when there is no photo.</summary>
        string LinkFor(string? key);
    }

    /// <summary>Photos of daily reports. The report keeps the key; the link is made each time it is read.</summary>
    public class ReportPhotoStore : IReportPhotoStore
    {
        public const long MaxBytes = 15 * 1024 * 1024;

        private readonly IAmazonS3 _s3;
        private readonly ILogger<ReportPhotoStore> _logger;
        private readonly string _bucket;

        public ReportPhotoStore(IAmazonS3 s3, IConfiguration configuration, ILogger<ReportPhotoStore> logger)
        {
            _s3 = s3;
            _logger = logger;
            _bucket = PhotoFile.Bucket(configuration);
        }

        public async Task<StoredPhoto> SaveAsync(string companyId, Guid reportId, IFormFile? file)
        {
            if (file == null || file.Length == 0) return new StoredPhoto(null, 400, "A photo file is required.");
            if (file.Length > MaxBytes) return new StoredPhoto(null, 400, "The photo is larger than 15 MB.");

            var type = await PhotoFile.DetectTypeAsync(file);
            if (type == null) return new StoredPhoto(null, 400, "The file is not a photo.");

            var extension = type == "image/jpeg" ? "jpg" : type["image/".Length..];
            var key = $"reports/{companyId}/{reportId}/{Guid.NewGuid()}.{extension}";
            try
            {
                await using var stream = file.OpenReadStream();
                await _s3.PutObjectAsync(new PutObjectRequest
                {
                    BucketName = _bucket,
                    Key = key,
                    InputStream = stream,
                    ContentType = type
                });
                return new StoredPhoto(key);
            }
            catch (AmazonS3Exception ex)
            {
                _logger.LogError(ex, "Could not store a photo of report {ReportId} (company {CompanyId}).", reportId, companyId);
                return new StoredPhoto(null, 502, "Could not store the photo.");
            }
        }

        public async Task DeleteAsync(string? key)
        {
            if (!IsStored(key)) return;
            try
            {
                await _s3.DeleteObjectAsync(_bucket, key);
            }
            catch (AmazonS3Exception ex)
            {
                _logger.LogError(ex, "Could not delete the report photo {Key}.", key);
            }
        }

        public string LinkFor(string? key) =>
            !IsStored(key) ? "" : S3PresignHelper.GeneratePresignedGetUrl(_s3, _logger, _bucket, key!, TimeSpan.FromHours(1));

        // Earlier versions saved "{id}_{file name}" and discarded the file, so there is nothing to open.
        private static bool IsStored(string? key) =>
            !string.IsNullOrEmpty(key) && !key[(key.LastIndexOf('/') + 1)..].Contains('_');
    }
}
