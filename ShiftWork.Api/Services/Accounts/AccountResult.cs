namespace ShiftWork.Api.Services.Accounts
{
    /// <summary>What a request about an account answers.</summary>
    public record AccountResult(int Status, object? Body = null)
    {
        public static AccountResult Ok(object body) => new(200, body);
        public static readonly AccountResult Accepted = new(202);
        public static readonly AccountResult Done = new(204);
        public static AccountResult Problem(int status, string code) => new(status, new DTOs.AccountError(code));

        public static readonly AccountResult WrongSignIn = Problem(401, "wrong_sign_in");
        public static readonly AccountResult Locked = Problem(429, "locked");
        public static readonly AccountResult BadLink = Problem(404, "link_expired");
    }

    public enum PasswordCheck { Right, Wrong, Locked }
}
