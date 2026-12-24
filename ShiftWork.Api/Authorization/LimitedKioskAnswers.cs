using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using ShiftWork.Api.DTOs;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Services;

namespace ShiftWork.Api.Authorization
{
    /// <summary>
    /// Answers name punches, not a company, so <see cref="SiteScopeFilter"/> cannot see them: a site-limited member
    /// answers for their own punches and for those they may touch.
    /// </summary>
    public sealed class LimitedKioskAnswersAttribute : TypeFilterAttribute
    {
        public LimitedKioskAnswersAttribute() : base(typeof(LimitedKioskAnswersFilter)) { }
    }

    public sealed class LimitedKioskAnswersFilter : IAsyncActionFilter
    {
        private readonly ShiftWorkContext _db;
        private readonly ISiteAccessService _access;

        public LimitedKioskAnswersFilter(ShiftWorkContext db, ISiteAccessService access)
        {
            _db = db;
            _access = access;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var ids = context.ActionArguments.Values.OfType<List<SubmitKioskAnswerDto>>()
                .SelectMany(a => a).Select(a => a.ShiftEventId).Distinct().ToList();
            var punches = await _db.ShiftEvents.AsNoTracking().Where(e => ids.Contains(e.EventLogId)).ToListAsync();
            foreach (var company in punches.GroupBy(p => p.CompanyId))
            {
                var scope = await _access.ScopeAsync(company.Key, context.HttpContext.User);
                if (company.All(p => !scope.Limited || scope.IsOwn(p.PersonId)
                        || (scope.SeesPerson(p.PersonId) && (p.LocationId ?? PunchMarks.Read(p.EventObject).LocationId) is var site && (site == null || scope.Sees(site)))))
                    continue;
                context.Result = new NotFoundObjectResult(new { message = "Punch or question not found." });
                return;
            }
            await next();
        }
    }
}
