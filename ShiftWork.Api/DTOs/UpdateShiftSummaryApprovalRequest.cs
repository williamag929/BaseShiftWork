using System;

namespace ShiftWork.Api.DTOs
{
    public class UpdateShiftSummaryApprovalRequest
    {
        public int PersonId { get; set; }
        public DateTime Day { get; set; }
        // not_shifted | shifted | approved | avoid
        public string Status { get; set; } = "shifted";
        /// <summary>Ignored: the approver comes from the signed-in user. Kept so older clients still work.</summary>
        public int? ApprovedBy { get; set; }
        public string? Notes { get; set; }
    }
}
