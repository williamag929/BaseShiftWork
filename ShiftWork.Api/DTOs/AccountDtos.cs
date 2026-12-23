using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ShiftWork.Api.DTOs
{
    public record SessionTokens(string AccessToken, DateTime AccessExpiresAt, string RenewalToken, DateTime SessionExpiresAt)
    {
        [JsonIgnore] public string Client { get; init; } = "phone";
        [JsonIgnore] public bool Remember { get; init; }
    }

    /// <summary>What a browser gets. Its renewal token travels only in the cookie, where page scripts can't read it.</summary>
    public record WebSession(string AccessToken, DateTime AccessExpiresAt, DateTime SessionExpiresAt);
    public record SessionDto(Guid SessionId, string Client, string? Device, DateTime CreatedAt, DateTime LastUsedAt, bool Current);

    /// <summary>The password was right and a code is still needed.</summary>
    public record SecondStepNeeded(string Ticket)
    {
        public bool SecondStep => true;
    }

    public record AccountError(string Code);

    public record SignUpRequest(string Email, string DisplayName, string CompanyName, string CompanyEmail, string TimeZone, string? CompanyPhone = null, string? Language = null, bool OwnerIsEmployee = false);
    public record SignInRequest(string Email, string Password, string? Client = null, string? Device = null, bool Remember = false);
    public record SignInCodeRequest(string Ticket, string Code);
    public record RenewRequest(string? RenewalToken = null);
    public record EmailRequest(string Email);
    public record VerifyEmailRequest(string Token, string? Password = null, string? Client = null, string? Device = null);
    public record ResetPasswordRequest(string Token, string Password);
    public record ChangePasswordRequest(string Current, string Password);
    public record CodeRequest(string Code);
    public record PasswordRequest(string Password);
    public record DisableSecondStepRequest(string Password, string Code);
    public record AcceptInvitationRequest(string Token, string Password, string? Client = null, string? Device = null);
    public record InvitePersonRequest(List<int>? RoleIds);

    public record MeDto(Guid AccountId, string Email, bool EmailVerified, string DisplayName, string? Language, bool SecondStepOn, bool SecondStepRequired, IReadOnlyList<MyCompanyDto> Companies);
    public record MyCompanyDto(string CompanyId, string Name, IReadOnlyList<string> Roles, int? PersonId);
    public record InvitationDto(string CompanyName, string PersonName, string Email, bool HasAccount);
    public record SecondStepSetup(string Secret, string Uri);
    public record RecoveryCodes(IReadOnlyList<string> Codes);
}
