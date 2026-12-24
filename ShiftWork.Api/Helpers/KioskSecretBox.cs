namespace ShiftWork.Api.Helpers
{
    /// <summary>The box of the tablets' PIN keys.</summary>
    public class KioskSecretBox : SecretBox
    {
        public const string SecretVariable = "KIOSK_KEY_SECRET";

        public KioskSecretBox(params string?[] secrets) : base("loqzen-kiosk-pin-key", secrets) { }
    }
}
