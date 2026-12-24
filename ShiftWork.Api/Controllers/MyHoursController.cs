using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShiftWork.Api.Services;
using System.Threading.Tasks;

namespace ShiftWork.Api.Controllers
{
    /// <summary>The signed-in person's own hours. Who that is comes from the session, never from the request.</summary>
    [ApiController]
    [Route("api/companies/{companyId}/my-hours")]
    public class MyHoursController : ControllerBase
    {
        private readonly IMyHoursService _hours;
        private readonly IActingPersonService _actingPerson;

        public MyHoursController(IMyHoursService hours, IActingPersonService actingPerson)
        {
            _hours = hours;
            _actingPerson = actingPerson;
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Get(string companyId)
        {
            var person = (await _actingPerson.ResolveAsync(User, companyId)).PersonId;
            return person is { } id ? Ok(await _hours.GetAsync(companyId, id)) : NotFound();
        }
    }
}
