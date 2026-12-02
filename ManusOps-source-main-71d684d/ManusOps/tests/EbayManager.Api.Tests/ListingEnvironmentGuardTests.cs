using EbayManager.Api.Features.Listings;
using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Tests;

/// <summary>
/// Quyết định 2026-09-03 (M1): store Production đăng được khi ALLOW_EBAY_PRODUCTION=true;
/// không bao giờ đăng chéo môi trường; app không tự chuyển Production.
/// </summary>
public class ListingEnvironmentGuardTests
{
    [Fact]
    public void Sandbox_store_on_sandbox_server_can_publish()
    {
        var options = new EbayAuthOptions { Environment = "Sandbox", AllowProduction = false };
        Assert.Null(ListingService.EnvironmentPublishError(options, "Sandbox"));
    }

    [Fact]
    public void Production_store_is_blocked_when_flag_off_even_if_env_says_production()
    {
        var options = new EbayAuthOptions { Environment = "Production", AllowProduction = false };
        var error = ListingService.EnvironmentPublishError(options, "Production");
        Assert.NotNull(error);
        Assert.Contains("ALLOW_EBAY_PRODUCTION", error);
    }

    [Fact]
    public void Production_store_can_publish_when_flag_on()
    {
        var options = new EbayAuthOptions { Environment = "Production", AllowProduction = true };
        Assert.Null(ListingService.EnvironmentPublishError(options, "Production"));
    }

    [Fact]
    public void Sandbox_store_cannot_publish_on_production_server()
    {
        var options = new EbayAuthOptions { Environment = "Production", AllowProduction = true };
        var error = ListingService.EnvironmentPublishError(options, "Sandbox");
        Assert.NotNull(error);
        Assert.Contains("Sandbox", error);
        Assert.Contains("Production", error);
    }
}
