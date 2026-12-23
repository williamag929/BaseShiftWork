using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using Amazon.S3.Util;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Models;
using System;
using System.IO;
using System.Threading.Tasks;

namespace ShiftWork.Api.Services
{
    /// <summary>
    /// Defines the contract for the AWS S3 service.
    /// </summary>
    public interface IAwsS3Service
    {
        Task<AwsS3Response> UploadFileAsync(string bucketName, IFormFile file);
    }

    /// <summary>
    /// Service for interacting with AWS S3.
    /// </summary>
    public class AwsS3Service : IAwsS3Service
    {
        private readonly IAmazonS3 _s3Client;
        private readonly ILogger<AwsS3Service> _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="AwsS3Service"/> class.
        /// </summary>
        public AwsS3Service(IAmazonS3 s3Client, ILogger<AwsS3Service> logger)
        {
            _s3Client = s3Client ?? throw new ArgumentNullException(nameof(s3Client));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// A link that opens the file for a week, the longest S3 can sign in every region.
        /// </summary>
        public static string LinkFor(IAmazonS3 s3, string bucketName, string key) =>
            s3.GetPreSignedURL(new GetPreSignedUrlRequest
            {
                BucketName = bucketName,
                Key = key,
                Expires = DateTime.UtcNow.AddDays(7).AddMinutes(-1)
            });

        /// <summary>
        /// Uploads a file to an S3 bucket.
        /// </summary>
        public async Task<AwsS3Response> UploadFileAsync(string bucketName, IFormFile file)
        {
            try
            {
                _logger.LogInformation("Uploading file to S3 bucket '{BucketName}' in region '{Region}'", bucketName, _s3Client.Config.RegionEndpoint?.SystemName);

                // Validate that the target bucket exists in the configured region
                var exists = await AmazonS3Util.DoesS3BucketExistV2Async(_s3Client, bucketName);
                if (!exists)
                {
                    var autoCreate = (Environment.GetEnvironmentVariable("AWS_S3_AUTO_CREATE") ?? "false").Equals("true", StringComparison.OrdinalIgnoreCase);
                    if (autoCreate)
                    {
                        _logger.LogWarning("Bucket '{BucketName}' not found. Attempting auto-create (AWS_S3_AUTO_CREATE=true).", bucketName);
                        try
                        {
                            var putBucketRequest = new PutBucketRequest { BucketName = bucketName, UseClientRegion = true };
                            var createResp = await _s3Client.PutBucketAsync(putBucketRequest);
                            _logger.LogInformation("Auto-created bucket '{BucketName}' (StatusCode={Status}).", bucketName, (int)createResp.HttpStatusCode);
                        }
                        catch (Exception bex)
                        {
                            _logger.LogError(bex, "Failed to auto-create bucket '{BucketName}'.", bucketName);
                            return new AwsS3Response { StatusCode = 404, Message = $"Bucket '{bucketName}' not found and auto-create failed: {bex.Message}" };
                        }
                    }
                    else
                    {
                        _logger.LogError("S3 bucket '{BucketName}' not found in region '{Region}' and auto-create disabled.", bucketName, _s3Client.Config.RegionEndpoint?.SystemName);
                        return new AwsS3Response { StatusCode = 404, Message = $"Bucket '{bucketName}' not found in region '{_s3Client.Config.RegionEndpoint?.SystemName}'. Set AWS_S3_AUTO_CREATE=true to create automatically." };
                    }
                }

                await using var memoryStream = new MemoryStream();
                await file.CopyToAsync(memoryStream);
                memoryStream.Position = 0;

                var fileExt = Path.GetExtension(file.FileName);
                var fileName = $"{Guid.NewGuid()}{fileExt}";

                var putRequest = new PutObjectRequest
                {
                    BucketName = bucketName,
                    Key = fileName,
                    InputStream = memoryStream,
                    ContentType = file.ContentType
                };
                putRequest.Headers.CacheControl = "public, max-age=31536000";

                var response = await _s3Client.PutObjectAsync(putRequest);

                _logger.LogInformation("File '{FileName}' uploaded to bucket '{BucketName}' successfully.", fileName, bucketName);

                return new AwsS3Response { StatusCode = (int)response.HttpStatusCode, Message = LinkFor(_s3Client, bucketName, fileName) };
            }
            catch (AmazonS3Exception e)
            {
                _logger.LogError(e, "Error uploading file to bucket '{BucketName}'.", bucketName);
                return new AwsS3Response { StatusCode = (int)e.StatusCode, Message = e.Message };
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Unexpected error uploading file to bucket '{BucketName}'.", bucketName);
                throw;
            }
        }
    }
}
