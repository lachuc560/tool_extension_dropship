namespace EbayManager.Api.Common.Jwt;

public class JwtOptions
{
    public string Issuer { get; set; } = "EbayManager";
    public string Audience { get; set; } = "EbayManager";
    public string Secret { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 480;
}
