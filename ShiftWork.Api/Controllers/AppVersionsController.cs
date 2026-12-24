using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;

namespace ShiftWork.Api.Controllers
{
    /// <summary>Which versions of the apps still work. Read before signing in.</summary>
    [ApiController]
    [Route("api/app-versions")]
    public class AppVersionsController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AppVersionsController(IConfiguration configuration) => _configuration = configuration;

        [HttpGet]
        [AllowAnonymous]
        [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
        public ActionResult<AppVersionDto> Get([FromQuery] string? app, [FromQuery] string? platform) =>
            AppVersionSettings.For(_configuration, app, platform);
    }
}
