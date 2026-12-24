using System;
using System.Text.Json.Serialization.Metadata;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ShiftWork.Api.Helpers
{
    /// <summary>
    /// People and punches keep the link their photo was uploaded with, and links expire.
    /// Every "photoUrl" the API sends is signed again if the photo is ours.
    /// </summary>
    public class PhotoLinks
    {
        private readonly IAmazonS3 _s3;
        private readonly ILogger<PhotoLinks> _logger;
        private readonly string _bucket;

        public PhotoLinks(IAmazonS3 s3, IConfiguration configuration, ILogger<PhotoLinks> logger)
        {
            _s3 = s3;
            _logger = logger;
            _bucket = PhotoFile.Bucket(configuration);
        }

        public string? Fresh(string? url)
        {
            if (OurKey(url) is not { } key) return url;
            var link = S3PresignHelper.GeneratePresignedGetUrl(_s3, _logger, _bucket, key, TimeSpan.FromDays(6));
            return link.Length > 0 ? link : url;
        }

        /// <summary>For the serializer: makes every string property named "photoUrl" a fresh link.</summary>
        public void SignPhotoUrls(JsonTypeInfo type)
        {
            foreach (var property in type.Properties)
            {
                if (property.PropertyType != typeof(string) || property.Get is not { } read ||
                    !property.Name.Equals("photoUrl", StringComparison.OrdinalIgnoreCase)) continue;
                property.Get = owner => Fresh((string?)read(owner));
            }
        }

        // Uploaded photos sit at the top of the bucket. Anything in a folder, such as the photos of a
        // report, belongs to one company and is not opened by a link somebody saved in a profile.
        private string? OurKey(string? url) => KeyIn(url, _bucket);

        /// <summary>Whether an address is one of the photos uploaded here.</summary>
        public static bool IsOurs(string? url, string bucket) => KeyIn(url, bucket) != null;

        /// <summary>The name of the stored file behind such an address, or null when it is not one of ours.</summary>
        public static string? KeyOf(string? url, string bucket) => KeyIn(url, bucket);

        private static string? KeyIn(string? url, string bucket)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                !uri.Host.EndsWith(".amazonaws.com", StringComparison.OrdinalIgnoreCase)) return null;

            var path = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
            if (uri.Host.StartsWith("s3.", StringComparison.OrdinalIgnoreCase))
            {
                if (!path.StartsWith(bucket + "/", StringComparison.Ordinal)) return null;
                path = path[(bucket.Length + 1)..];
            }
            else if (!uri.Host.StartsWith(bucket + ".s3.", StringComparison.OrdinalIgnoreCase)) return null;

            return path.Length > 0 && !path.Contains('/') ? path : null;
        }
    }
}
