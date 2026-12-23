using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ShiftWork.Api.Helpers
{
    /// <summary>What counts as a photo, and where photos are kept. The client decides neither.</summary>
    public static class PhotoFile
    {
        public const string DefaultBucket = "shiftwork-photos";

        public static string Bucket(IConfiguration configuration) =>
            configuration["KioskSettings:PhotoBucket"] is { Length: > 0 } name ? name : DefaultBucket;

        /// <summary>The image type written in the file itself, or null when it is not a photo.</summary>
        public static async Task<string?> DetectTypeAsync(IFormFile file)
        {
            var head = new byte[12];
            await using var stream = file.OpenReadStream();
            var read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false);

            if (read >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return "image/jpeg";
            if (read >= 4 && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47) return "image/png";
            if (read < 12) return null;

            var text = Encoding.ASCII.GetString(head);
            if (text.StartsWith("RIFF", StringComparison.Ordinal) && text.EndsWith("WEBP", StringComparison.Ordinal)) return "image/webp";
            if (text[4..8] == "ftyp" && new[] { "heic", "heix", "mif1", "msf1" }.Contains(text[8..12])) return "image/heic";
            return null;
        }

        /// <summary>Why a punch photo cannot be stored, or null when it can.</summary>
        public static async Task<string?> PunchPhotoProblemAsync(IFormFile? file, long maxBytes)
        {
            if (file == null || file.Length == 0) return "A photo file is required.";
            if (file.Length > maxBytes) return $"The photo is larger than {maxBytes / (1024 * 1024)} MB.";
            // The declared type is what storage serves the file as, so it has to be an image too.
            if (!IsPunchType(file.ContentType)) return "Only JPEG or PNG photos are accepted.";
            return IsPunchType(await DetectTypeAsync(file)) ? null : "The file is not a valid JPEG or PNG image.";
        }

        private static bool IsPunchType(string? type) =>
            string.Equals(type, "image/jpeg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(type, "image/png", StringComparison.OrdinalIgnoreCase);
    }
}
