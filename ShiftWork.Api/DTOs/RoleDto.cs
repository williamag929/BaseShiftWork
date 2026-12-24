using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    public class RoleDto
    {
        public int RoleId { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Status { get; set; } = "Active"; // Default status    
        public string CompanyId { get; set; }
        public List<string> Permissions { get; set; } = new();
        /// <summary>
        /// Sent by a screen that shows "all sites". Without it the sender cannot have meant to take that away: a page
        /// loaded before the permission existed would drop it unseen.
        /// </summary>
        public bool KnowsAllSites { get; set; }
        /// <summary>The same for "answer shift offers" on a new role.</summary>
        public bool KnowsShiftOffers { get; set; }
    }
}