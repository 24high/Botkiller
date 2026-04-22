namespace Botkiller.App.Models
{
    public sealed class SignatureVerificationResult
    {
        public SignatureState State { get; set; }

        public string Publisher { get; set; }

        public string Subject { get; set; }

        public string ErrorMessage { get; set; }

        public bool IsTrusted { get; set; }
    }
}