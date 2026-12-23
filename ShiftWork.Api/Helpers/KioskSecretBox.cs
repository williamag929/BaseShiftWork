using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ShiftWork.Api.Helpers
{
    /// <summary>
    /// Encrypts what the database must not hold in the clear (AES-256-GCM), with a key derived from a secret of
    /// the environment. The first secret seals; the others only open, so a secret can be changed.
    /// </summary>
    public class KioskSecretBox
    {
        public const string SecretVariable = "KIOSK_KEY_SECRET";
        private const string Version = "v1:";
        private const int NonceSize = 12, TagSize = 16;

        private readonly List<byte[]> _keys;

        public KioskSecretBox(params string?[] secrets)
        {
            _keys = secrets.Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(s!), 32,
                    info: Encoding.UTF8.GetBytes("loqzen-kiosk-pin-key")))
                .ToList();
            if (_keys.Count == 0) _keys.Add(RandomNumberGenerator.GetBytes(32));
        }

        public string Seal(string owner, byte[] plain)
        {
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var tag = new byte[TagSize];
            var cipher = new byte[plain.Length];
            using var aes = new AesGcm(_keys[0], TagSize);
            aes.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(owner));
            return Version + Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
        }

        /// <summary>Null when none of the secrets opens it, or it was sealed for another owner.</summary>
        public byte[]? Open(string owner, string sealedValue)
        {
            if (!sealedValue.StartsWith(Version, StringComparison.Ordinal)) return null;
            byte[] data;
            try { data = Convert.FromBase64String(sealedValue[Version.Length..]); }
            catch (FormatException) { return null; }
            if (data.Length < NonceSize + TagSize) return null;

            var plain = new byte[data.Length - NonceSize - TagSize];
            foreach (var key in _keys)
            {
                try
                {
                    using var aes = new AesGcm(key, TagSize);
                    aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize),
                        plain, Encoding.UTF8.GetBytes(owner));
                    return plain;
                }
                catch (AuthenticationTagMismatchException) { }
            }
            return null;
        }
    }
}
