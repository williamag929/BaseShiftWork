using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Controllers
{
    /// <summary>Stores the photo of a punch made on the web or on a phone.</summary>
    [ApiController]
    [Route("api/s3")]
    public class AwsS3BucketController : ControllerBase
    {
        public const long MaxBytes = 15 * 1024 * 1024;

        private readonly IAwsS3Service _s3;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AwsS3BucketController> _logger;

        public AwsS3BucketController(IAwsS3Service s3, IConfiguration configuration, ILogger<AwsS3BucketController> logger)
        {
            _s3 = s3;
            _configuration = configuration;
            _logger = logger;
        }

        /// <param name="bucketName">Ignored. Phones already installed still send a name here.</param>
        /// <param name="file">The photo.</param>
        [HttpPost("file/{bucketName}")]
        [Authorize]
        [RequestSizeLimit(MaxBytes + 1024 * 1024)]
        public async Task<IActionResult> AddFileToS3(string bucketName, IFormFile? file)
        {
            var problem = await PhotoFile.PunchPhotoProblemAsync(file, MaxBytes);
            if (problem != null) return BadRequest(new { message = problem });

            var response = await _s3.UploadFileAsync(PhotoFile.Bucket(_configuration), file!);
            if (response.StatusCode is < 200 or >= 300)
            {
                _logger.LogError("Photo upload failed: {Status} {Message}", response.StatusCode, response.Message);
                return StatusCode(502, new { message = "Could not store the photo." });
            }

            return Ok(new { url = response.Message });
        }
    }
}
