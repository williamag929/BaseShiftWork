using System;
using System.Text;

namespace ShiftWork.Api.Helpers
{
    public sealed class SecretsKeyMissingException : InvalidOperationException
    {
        public SecretsKeyMissingException() : base(
            $"The server can't keep Procore credentials yet: set {ProcoreSecrets.KeyVariable} (at least {ProcoreSecrets.MinimumKeyLength} characters) and restart it.") { }
    }

    /// <summary>
    /// The Procore credentials as the database holds them: encrypted, each value tied to its company and to its
    /// field. A value without the mark was stored before this and is read as it is until it gets encrypted.
    /// </summary>
    public sealed class ProcoreSecrets
    {
        public const string KeyVariable = "SECRETS_KEY";
        public const string PreviousKeyVariable = "SECRETS_KEY_PREVIOUS";
        public const string ClientSecret = "client-secret";
        public const string AccessToken = "access-token";
        public const int MinimumKeyLength = 32;
        private const string Mark = "sealed:";

        private readonly SecretBox? _box;

        public ProcoreSecrets(string? key, string? previousKey = null)
        {
            key = key?.Trim();
            if (key?.Length >= MinimumKeyLength) _box = new SecretBox("loqzen-procore", key, previousKey?.Trim());
        }

        public bool HasKey => _box != null;

        public static bool IsSealed(string? stored) => stored?.StartsWith(Mark, StringComparison.Ordinal) == true;

        public string Seal(string companyId, string purpose, string plain) =>
            _box == null
                ? throw new SecretsKeyMissingException()
                : Mark + _box.Seal(Owner(companyId, purpose), Encoding.UTF8.GetBytes(plain));

        /// <summary>Null when there is nothing stored, or what is stored can't be opened.</summary>
        public string? Open(string companyId, string purpose, string? stored) => Read(companyId, purpose, stored, out _);

        /// <summary>What should replace the stored value, or null when it can stay (or can't be opened).</summary>
        public string? Reseal(string companyId, string purpose, string? stored)
        {
            var plain = Read(companyId, purpose, stored, out var due);
            return HasKey && due && plain != null ? Seal(companyId, purpose, plain) : null;
        }

        private string? Read(string companyId, string purpose, string? stored, out bool due)
        {
            due = false;
            if (string.IsNullOrEmpty(stored)) return null;
            if (!stored.StartsWith(Mark, StringComparison.Ordinal))
            {
                due = true;
                return stored;
            }
            var plain = _box?.Open(Owner(companyId, purpose), stored[Mark.Length..], out due);
            return plain == null ? null : Encoding.UTF8.GetString(plain);
        }

        private static string Owner(string companyId, string purpose) => $"{companyId.ToLowerInvariant()}|{purpose}";
    }
}
