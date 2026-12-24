using System.Collections.Generic;

namespace ShiftWork.Api.DTOs
{
    /// <summary>Why the account can't be deleted yet: "clocked_in" or "only_admin", and in which company.</summary>
    public record DeletionBlocker(string Code, string CompanyName);

    /// <summary>What deleting the account would do, for the screen that asks to confirm it.</summary>
    public record DeletionPreview(bool SecondStepOn, List<string> Companies, List<string> ClosingCompanies, List<DeletionBlocker> Blockers);

    public record DeleteAccountRequest(string? Password, string? Code);
}
