using Microsoft.AspNetCore.Authorization;

namespace ShiftWork.Api.Authorization
{
    public class PermissionRequirement : IAuthorizationRequirement
    {
        public PermissionRequirement(string permissionKey, params string[] alsoAllowed)
        {
            PermissionKey = permissionKey;
            AlsoAllowed = alsoAllowed;
        }

        public string PermissionKey { get; }

        /// <summary>Other permissions that open the same door.</summary>
        public string[] AlsoAllowed { get; }
    }
}
