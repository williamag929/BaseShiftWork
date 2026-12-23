using System;

namespace ShiftWork.Api.Helpers
{
    public sealed class SecretsKeyMissingException : InvalidOperationException
    {
        public SecretsKeyMissingException() : base($"Set {ProcoreSecrets.KeyVariable} on the server before saving Procore credentials.") { }
    }

    public sealed class ProcoreSecrets
    {
        public const string KeyVariable = "SECRETS_KEY";
        public const string PreviousKeyVariable = "SECRETS_KEY_PREVIOUS";
        public const string ClientSecret = "client-secret";
        public const string AccessToken = "access-token";

        public ProcoreSecrets(string? key, string? previousKey = null) { }

        public bool HasKey => true;

        public string Seal(string companyId, string purpose, string plain) => plain;

        public string? Open(string companyId, string purpose, string? stored) => stored;
    }
}
