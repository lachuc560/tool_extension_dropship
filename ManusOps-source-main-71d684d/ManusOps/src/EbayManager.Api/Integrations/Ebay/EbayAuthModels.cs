namespace EbayManager.Api.Integrations.Ebay;

public class EbayAuthOptions
{
    public string Environment { get; set; } = "Sandbox";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RuName { get; set; } = string.Empty;
    public string Scopes { get; set; } = DefaultScopes;
    public bool AllowProduction { get; set; }

    public const string DefaultScopes =
        "https://api.ebay.com/oauth/api_scope " +
        "https://api.ebay.com/oauth/api_scope/sell.inventory " +
        "https://api.ebay.com/oauth/api_scope/sell.account " +
        "https://api.ebay.com/oauth/api_scope/sell.fulfillment " +
        "https://api.ebay.com/oauth/api_scope/sell.stores " +
        "https://api.ebay.com/oauth/api_scope/sell.finances " +
        "https://api.ebay.com/oauth/api_scope/commerce.identity.readonly " +
        "https://api.ebay.com/oauth/api_scope/commerce.message";

    public string ResolvedEnvironment =>
        AllowProduction && string.Equals(Environment, "Production", StringComparison.OrdinalIgnoreCase)
            ? "Production"
            : "Sandbox";

    public string AuthorizeUrl => ResolvedEnvironment == "Production"
        ? "https://auth.ebay.com/oauth2/authorize"
        : "https://auth.sandbox.ebay.com/oauth2/authorize";

    public string TokenUrl => ResolvedEnvironment == "Production"
        ? "https://api.ebay.com/identity/v1/oauth2/token"
        : "https://api.sandbox.ebay.com/identity/v1/oauth2/token";

    public string ApiBaseUrl => ResolvedEnvironment == "Production"
        ? "https://api.ebay.com"
        : "https://api.sandbox.ebay.com";

    public string IdentityBaseUrl => ResolvedEnvironment == "Production"
        ? "https://apiz.ebay.com"
        : "https://apiz.sandbox.ebay.com";
}

public class EbayTokenSet
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public int ExpiresIn { get; set; }
    public int? RefreshTokenExpiresIn { get; set; }
}

public class EbaySellerIdentity
{
    public string UserId { get; set; } = string.Empty;
    public string? Username { get; set; }
    public string? StoreName { get; set; }
}

public class EbayAuthRevokedException : Exception
{
    public EbayAuthRevokedException(string message) : base(message)
    {
    }
}

/// <summary>eBay token endpoint tạm thời không phục vụ (5xx/429/timeout) — thử lại sau, không đánh dấu store cần reconnect.</summary>
public class EbayAuthTransientException : Exception
{
    public EbayAuthTransientException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

public interface IEbayAuthClient
{
    Task<EbayTokenSet> ExchangeAuthorizationCodeAsync(string code, CancellationToken cancellationToken);
    Task<EbayTokenSet> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
    Task<EbaySellerIdentity> GetSellerIdentityAsync(string accessToken, CancellationToken cancellationToken);
    Task<string> GetApplicationTokenAsync(CancellationToken cancellationToken);
}
