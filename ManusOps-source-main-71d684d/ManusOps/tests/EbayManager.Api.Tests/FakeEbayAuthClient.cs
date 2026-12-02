using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Tests;

public class FakeEbayAuthClient : IEbayAuthClient
{
    public string AccessToken { get; set; } = "fake-access-token";
    public string RefreshToken { get; set; } = "fake-refresh-token";
    public string UserId { get; set; } = "sandbox-seller-1";
    public string Username { get; set; } = "sandbox_seller";
    public string StoreName { get; set; } = "Sandbox Store";
    public bool RevokeRefresh { get; set; }
    public bool TransientFailure { get; set; }
    public int ExchangeCalls { get; set; }
    public int RefreshCalls { get; set; }
    public int ApplicationTokenCalls { get; private set; }

    public Task<EbayTokenSet> ExchangeAuthorizationCodeAsync(string code, CancellationToken cancellationToken)
    {
        ExchangeCalls++;
        if (code == "bad-code")
        {
            throw new InvalidOperationException("invalid code");
        }

        return Task.FromResult(new EbayTokenSet
        {
            AccessToken = AccessToken,
            RefreshToken = RefreshToken,
            ExpiresIn = 7200,
            RefreshTokenExpiresIn = 86_400 * 18
        });
    }

    public Task<EbayTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        RefreshCalls++;
        if (RevokeRefresh)
        {
            throw new EbayAuthRevokedException("revoked");
        }

        if (TransientFailure)
        {
            throw new EbayAuthTransientException("eBay token endpoint trả 503.");
        }

        AccessToken = "fake-access-token-refreshed";
        return Task.FromResult(new EbayTokenSet
        {
            AccessToken = AccessToken,
            RefreshToken = refreshToken,
            ExpiresIn = 7200
        });
    }

    public Task<EbaySellerIdentity> GetSellerIdentityAsync(string accessToken, CancellationToken cancellationToken)
    {
        return Task.FromResult(new EbaySellerIdentity
        {
            UserId = UserId,
            Username = Username,
            StoreName = StoreName
        });
    }

    public Task<string> GetApplicationTokenAsync(CancellationToken cancellationToken)
    {
        ApplicationTokenCalls++;
        return Task.FromResult("fake-application-token");
    }
}
