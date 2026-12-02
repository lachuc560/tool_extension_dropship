using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EbayManager.Api.Integrations.Ebay;

public class EbayWebhookVerifier : IEbayWebhookVerifier
{
    private readonly IConfiguration _configuration;
    private readonly IEbayNotificationPublicKeyClient _publicKeys;
    private readonly ILogger<EbayWebhookVerifier> _logger;

    public EbayWebhookVerifier(
        IConfiguration configuration,
        IEbayNotificationPublicKeyClient publicKeys,
        ILogger<EbayWebhookVerifier> logger)
    {
        _configuration = configuration;
        _publicKeys = publicKeys;
        _logger = logger;
    }

    public bool TryValidateChallenge(string challengeCode, string endpoint, out string responseHash)
    {
        responseHash = string.Empty;
        var token = VerificationToken();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(challengeCode) || string.IsNullOrWhiteSpace(endpoint))
        {
            return false;
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(challengeCode + token + endpoint));
        responseHash = Convert.ToHexString(bytes).ToLowerInvariant();
        return true;
    }

    public async Task<bool> IsAuthenticAsync(HttpRequest request, string body, CancellationToken cancellationToken)
    {
        if (!request.Headers.TryGetValue("X-EBAY-SIGNATURE", out var header) || string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.ToString()));
            using var doc = JsonDocument.Parse(decoded);
            var root = doc.RootElement;
            var kid = root.TryGetProperty("kid", out var kidEl) ? kidEl.GetString() : null;
            var signatureB64 = root.TryGetProperty("signature", out var sigEl) ? sigEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(kid) || string.IsNullOrWhiteSpace(signatureB64))
            {
                return false;
            }

            var pem = await _publicKeys.GetPublicKeyPemAsync(kid, cancellationToken);
            if (string.IsNullOrWhiteSpace(pem))
            {
                return false;
            }

            var payload = Encoding.UTF8.GetBytes(body);
            var signature = Convert.FromBase64String(signatureB64);
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(pem);
            return ecdsa.VerifyData(payload, signature, HashAlgorithmName.SHA1)
                || ecdsa.VerifyData(payload, signature, HashAlgorithmName.SHA256);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "eBay webhook signature verification failed");
            return false;
        }
    }

    private string VerificationToken() =>
        _configuration["EBAY_NOTIFICATION_VERIFICATION_TOKEN"] ?? string.Empty;
}
