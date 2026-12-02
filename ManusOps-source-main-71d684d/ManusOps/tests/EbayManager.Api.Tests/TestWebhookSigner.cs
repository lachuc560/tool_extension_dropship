using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Tests;

public class FakeNotificationPublicKeyClient : IEbayNotificationPublicKeyClient
{
    public string Pem { get; set; } = TestWebhookSigner.PublicKeyPem;

    public Task<string?> GetPublicKeyPemAsync(string kid, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(string.Equals(kid, TestWebhookSigner.Kid, StringComparison.Ordinal) ? Pem : null);
}

public static class TestWebhookSigner
{
    public const string Kid = "test-kid";
    private static readonly ECDsa Key = CreateKey();
    public static readonly string PublicKeyPem = Key.ExportSubjectPublicKeyInfoPem();

    public static string SignHeader(string body)
    {
        var signature = Key.SignData(Encoding.UTF8.GetBytes(body), HashAlgorithmName.SHA1);
        var json = JsonSerializer.Serialize(new
        {
            alg = "ECDSA",
            kid = Kid,
            signature = Convert.ToBase64String(signature)
        });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    public static string InboxPayload(
        string notificationId,
        string messageId,
        string conversationId,
        string sender,
        string recipient,
        string body,
        string? listingId = "111")
    {
        return JsonSerializer.Serialize(new
        {
            metadata = new { topic = "COMMERCE_INBOX", schemaVersion = "1.0" },
            notification = new
            {
                notificationId,
                eventDate = DateTimeOffset.UtcNow,
                data = new
                {
                    messageId,
                    conversationId,
                    messageBody = body,
                    senderUserName = sender,
                    recipientUserName = recipient,
                    listingId
                }
            }
        });
    }

    private static ECDsa CreateKey()
    {
        var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return ecdsa;
    }
}
