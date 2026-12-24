using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using ShiftWork.Api.Data;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace ShiftWork.Api.Authorization
{
    public class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly ShiftWorkContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public PermissionAuthorizationHandler(
            ShiftWorkContext context,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _httpContextAccessor = httpContextAccessor ?? throw new ArgumentNullException(nameof(httpContextAccessor));
        }

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            var httpContext = context.Resource as HttpContext
                ?? (context.Resource as Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext)?.HttpContext
                ?? (context.Resource as ActionContext)?.HttpContext
                ?? _httpContextAccessor.HttpContext;

            if (httpContext == null)
            {
                return;
            }

            var companyId = RouteCompany.Of(httpContext);
            if (string.IsNullOrWhiteSpace(companyId))
            {
                return;
            }

            var companyUser = await CompanyMember.FindAsync(_context, context.User, companyId);

            if (companyUser is not { IsActive: true })
            {
                return;
            }

            var keys = requirement.AlsoAllowed.Append(requirement.PermissionKey).ToArray();
            var hasPermission = await _context.UserRoles
                .AsNoTracking()
                .Where(ur => ur.CompanyUserId == companyUser.CompanyUserId && ur.CompanyId == companyId)
                .SelectMany(ur => _context.RolePermissions.Where(rp => rp.RoleId == ur.RoleId))
                .Select(rp => rp.Permission)
                .AnyAsync(p => keys.Contains(p.Key));

            if (hasPermission)
            {
                context.Succeed(requirement);
            }
        }
    }
}
