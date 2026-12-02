using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class TeamPricingTests(CustomWebAppFactory factory) : IClassFixture<CustomWebAppFactory>
{
    private async Task<(HttpClient Client, Guid TeamId)> ActorAsync(UserRole role, Guid? teamId = null)
    {
        var client = factory.CreateClient();
        var user = new User { Id = Guid.NewGuid(), Email = $"pricing-{Guid.NewGuid():N}@example.test", DisplayName = "Người thử giá", Role = role };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (teamId is null)
            {
                var team = new Team { Id = Guid.NewGuid(), Name = $"Giá {Guid.NewGuid():N}" };
                db.Teams.Add(team);
                teamId = team.Id;
            }
            user.TeamId = teamId;
            user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(user, "PricingTest123!");
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }
        var token = await TestAuth.LoginAsync(client, user.Email, "PricingTest123!");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, teamId.Value);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid teamId, decimal markup, decimal? roundTo, Dictionary<string, decimal>? sourceMarkupPercents = null) =>
        client.PutAsJsonAsync($"/api/teams/{teamId}/pricing", new { defaultMarkupPercent = markup, roundTo, sourceMarkupPercents });

    private static async Task<JsonElement> ImportAsync(HttpClient client, Guid teamId, decimal cost, string currency = "USD", string source = "Amazon")
    {
        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "Thử giá import" });
        keyResponse.EnsureSuccessStatusCode();
        var key = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("apiKey").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/source-products/import");
        request.Headers.Add("X-Api-Key", key);
        request.Content = JsonContent.Create(new
        {
            source, sourceProductId = $"PRICING-{Guid.NewGuid():N}",
            sourceUrl = source == "Walmart" ? "https://www.walmart.com/ip/test/123456789" : "https://www.amazon.com/dp/B012345678", title = "Áo cotton thử giá", price = cost, currency,
            images = new[] { "https://m.media-amazon.com/images/I/test.jpg" }, channel = "Dropship"
        });
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Theory]
    [InlineData(UserRole.SystemAdmin, HttpStatusCode.OK)]
    [InlineData(UserRole.TeamAdmin, HttpStatusCode.OK)]
    [InlineData(UserRole.Employee, HttpStatusCode.Forbidden)]
    [InlineData(UserRole.Accountant, HttpStatusCode.Forbidden)]
    public async Task Own_team_can_read_but_only_admins_can_write(UserRole role, HttpStatusCode expected)
    {
        var (client, teamId) = await ActorAsync(role);
        var initial = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(teamId, initial.GetProperty("teamId").GetGuid());
        Assert.Equal(0, initial.GetProperty("defaultMarkupPercent").GetDecimal());
        Assert.Equal(JsonValueKind.Null, initial.GetProperty("roundTo").ValueKind);
        Assert.Equal(JsonValueKind.Null, initial.GetProperty("updatedAt").ValueKind);
        Assert.Equal(expected, (await PutAsync(client, teamId, 30m, .99m)).StatusCode);
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(expected == HttpStatusCode.OK ? 30m : 0m, saved.GetProperty("defaultMarkupPercent").GetDecimal());
    }

    [Theory]
    [InlineData(UserRole.TeamAdmin)]
    [InlineData(UserRole.Employee)]
    [InlineData(UserRole.Accountant)]
    public async Task Other_team_settings_are_hidden_and_cannot_be_overwritten(UserRole role)
    {
        var (owner, otherTeam) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(owner, otherTeam, 70, .95m)).EnsureSuccessStatusCode();
        var (client, _) = await ActorAsync(role);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/teams/{otherTeam}/pricing")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(client, otherTeam, 99, null)).StatusCode);
        var unchanged = await owner.GetFromJsonAsync<JsonElement>($"/api/teams/{otherTeam}/pricing");
        Assert.Equal(70m, unchanged.GetProperty("defaultMarkupPercent").GetDecimal());
    }

    [Fact]
    public async Task System_admin_can_upsert_another_team_and_missing_team_is_404()
    {
        var (client, _) = await ActorAsync(UserRole.SystemAdmin);
        var (_, teamId) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(client, teamId, 30, .99m)).EnsureSuccessStatusCode();
        var first = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        (await PutAsync(client, teamId, 40, null)).EnsureSuccessStatusCode();
        var second = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(40m, second.GetProperty("defaultMarkupPercent").GetDecimal());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("roundTo").ValueKind);
        Assert.True(second.GetProperty("updatedAt").GetDateTimeOffset() >= first.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(client, Guid.NewGuid(), 30, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/teams/{Guid.NewGuid()}/pricing")).StatusCode);
    }

    [Theory]
    [InlineData(-90.01, null, "defaultMarkupPercent")]
    [InlineData(500.01, null, "defaultMarkupPercent")]
    [InlineData(30, -0.01, "roundTo")]
    [InlineData(30, 1.0, "roundTo")]
    [InlineData(30, 0.999, "roundTo")]
    [InlineData(30, 0.001, "roundTo")]
    public async Task Invalid_values_return_field_errors_and_preserve_saved_setting(decimal markup, double? roundTo, string field)
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(client, teamId, 30, .95m)).EnsureSuccessStatusCode();
        var response = await PutAsync(client, teamId, markup, (decimal?)roundTo);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(error.GetProperty("fieldErrors").TryGetProperty(field, out _));
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(30m, saved.GetProperty("defaultMarkupPercent").GetDecimal());
        Assert.Equal(.95m, saved.GetProperty("roundTo").GetDecimal());
    }

    [Theory]
    [InlineData(-90, 0)]
    [InlineData(500, .99)]
    [InlineData(0, .25)]
    public async Task Range_edges_and_arbitrary_hundredths_are_saved(decimal markup, decimal roundTo)
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(client, teamId, markup, (decimal?)roundTo)).EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(markup, saved.GetProperty("defaultMarkupPercent").GetDecimal());
        Assert.Equal(roundTo, saved.GetProperty("roundTo").GetDecimal());
    }

    [Theory]
    [InlineData(10, 30, null, 13)]
    [InlineData(10, 30, .99, 12.99)]
    [InlineData(10, 30, .95, 12.95)]
    [InlineData(10, 30, .49, 12.49)]
    [InlineData(12.73, 0, .99, 12.99)]
    [InlineData(9.99, 30, null, 12.99)]
    [InlineData(10.05, 10, null, 11.06)]
    [InlineData(10, -90, null, 1)]
    public async Task Usd_import_applies_team_pricing_without_changing_source_or_cost(decimal cost, decimal markup, double? roundTo, decimal expected)
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(client, teamId, markup, (decimal?)roundTo)).EnsureSuccessStatusCode();
        var imported = await ImportAsync(client, teamId, cost, " usd ");
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{imported.GetProperty("productId").GetGuid()}");
        var source = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{imported.GetProperty("sourceProductId").GetGuid()}");
        Assert.Equal(expected, product.GetProperty("salePrice").GetDecimal());
        Assert.Equal(cost, product.GetProperty("costPrice").GetDecimal());
        Assert.Equal(cost, source.GetProperty("price").GetDecimal());
        Assert.Equal("USD", product.GetProperty("currency").GetString());
        Assert.Equal("Draft", product.GetProperty("status").GetString());
        // Đổi cấu hình chỉ áp dụng lượt nhập sau, không được viết lại giá đã có trong kho.
        (await PutAsync(client, teamId, 0, null)).EnsureSuccessStatusCode();
        var oldProduct = await client.GetFromJsonAsync<JsonElement>($"/api/products/{imported.GetProperty("productId").GetGuid()}");
        Assert.Equal(expected, oldProduct.GetProperty("salePrice").GetDecimal());
    }

    [Theory]
    [InlineData("VND", true)]
    [InlineData("VND", false)]
    [InlineData("GBP", true)]
    public async Task Non_usd_keeps_source_price_and_adds_currency_warning(string currency, bool configured)
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        if (configured) (await PutAsync(client, teamId, 30, .99m)).EnsureSuccessStatusCode();
        var imported = await ImportAsync(client, teamId, 350000m, currency);
        Assert.Contains(imported.GetProperty("warnings").EnumerateArray(), warning => warning.GetString() == $"Giá nguồn là {currency}, cần đặt giá bán USD trước khi listing");
        var product = await client.GetFromJsonAsync<JsonElement>($"/api/products/{imported.GetProperty("productId").GetGuid()}");
        var source = await client.GetFromJsonAsync<JsonElement>($"/api/source-products/{imported.GetProperty("sourceProductId").GetGuid()}");
        Assert.Equal(350000m, product.GetProperty("salePrice").GetDecimal());
        Assert.Equal(350000m, product.GetProperty("costPrice").GetDecimal());
        Assert.Equal(350000m, source.GetProperty("price").GetDecimal());
        Assert.Equal(currency, product.GetProperty("currency").GetString());
    }

    [Fact]
    public async Task Reading_defaults_does_not_enable_pricing_or_leak_another_teams_markup_into_import()
    {
        var (admin, configuredTeam) = await ActorAsync(UserRole.SystemAdmin);
        var (_, untouchedTeam) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(admin, configuredTeam, 500, .99m)).EnsureSuccessStatusCode();
        var defaults = await admin.GetFromJsonAsync<JsonElement>($"/api/teams/{untouchedTeam}/pricing");
        Assert.Equal(JsonValueKind.Null, defaults.GetProperty("updatedAt").ValueKind);
        var imported = await ImportAsync(admin, untouchedTeam, 12.73m);
        var product = await admin.GetFromJsonAsync<JsonElement>($"/api/products/{imported.GetProperty("productId").GetGuid()}");
        Assert.Equal(12.73m, product.GetProperty("salePrice").GetDecimal());
        Assert.Equal(untouchedTeam, product.GetProperty("teamId").GetGuid());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Markup_overflow_is_a_price_error_without_partial_import(bool arithmeticOverflow)
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(client, teamId, 500, null)).EnsureSuccessStatusCode();
        var keyResponse = await client.PostAsJsonAsync("/api/api-keys", new { teamId, name = "Thử giới hạn giá" });
        keyResponse.EnsureSuccessStatusCode();
        var key = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("apiKey").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/source-products/import");
        request.Headers.Add("X-Api-Key", key);
        request.Content = JsonContent.Create(new
        {
            source = "Amazon", sourceProductId = $"LIMIT-{Guid.NewGuid():N}", sourceUrl = "https://www.amazon.com/dp/B012345678",
            title = "Kiểm tra giới hạn giá", price = arithmeticOverflow ? decimal.MaxValue : 9999999999999999m,
            currency = "USD", images = new[] { "https://m.media-amazon.com/images/I/test.jpg" }, channel = "Dropship"
        });
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(error.GetProperty("fieldErrors").TryGetProperty("price", out _));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(db.Products.Any(p => p.TeamId == teamId));
        Assert.False(db.SourceProducts.Any(p => p.TeamId == teamId));
    }

    [Fact]
    public async Task Source_markup_overrides_default_only_for_that_source_and_is_kept_when_omitted()
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        // Client gửi tên thường vẫn lưu theo tên chuẩn để import (dùng "Walmart") tra được.
        (await PutAsync(client, teamId, 30, .99m, new Dictionary<string, decimal> { ["walmart"] = -5 })).EnsureSuccessStatusCode();
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(-5m, saved.GetProperty("sourceMarkupPercents").GetProperty("Walmart").GetDecimal());

        var walmart = await ImportAsync(client, teamId, 20m, source: "Walmart");
        var amazon = await ImportAsync(client, teamId, 20m, source: "Amazon");
        var walmartProduct = await client.GetFromJsonAsync<JsonElement>($"/api/products/{walmart.GetProperty("productId").GetGuid()}");
        var amazonProduct = await client.GetFromJsonAsync<JsonElement>($"/api/products/{amazon.GetProperty("productId").GetGuid()}");
        // Walmart giảm 5%: 20 × 0,95 = 19 → đuôi .99 thành 18.99; Amazon vẫn theo mức chung 30%: 26 → 25.99.
        Assert.Equal(18.99m, walmartProduct.GetProperty("salePrice").GetDecimal());
        Assert.Equal(20m, walmartProduct.GetProperty("costPrice").GetDecimal());
        Assert.Equal(25.99m, amazonProduct.GetProperty("salePrice").GetDecimal());

        // Không gửi sourceMarkupPercents = giữ nguyên; gửi {} = bỏ hết.
        (await PutAsync(client, teamId, 40, null)).EnsureSuccessStatusCode();
        var kept = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(-5m, kept.GetProperty("sourceMarkupPercents").GetProperty("Walmart").GetDecimal());
        (await PutAsync(client, teamId, 40, null, new Dictionary<string, decimal>())).EnsureSuccessStatusCode();
        var cleared = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(0, cleared.GetProperty("sourceMarkupPercents").EnumerateObject().Count());
    }

    [Theory]
    [InlineData("Shopee", 5)]
    [InlineData("Walmart", -90.01)]
    [InlineData("Walmart", 500.01)]
    public async Task Source_markup_rejects_unknown_source_or_out_of_range(string source, decimal markup)
    {
        var (client, teamId) = await ActorAsync(UserRole.TeamAdmin);
        (await PutAsync(client, teamId, 30, null, new Dictionary<string, decimal> { ["Walmart"] = -5 })).EnsureSuccessStatusCode();
        var response = await PutAsync(client, teamId, 30, null, new Dictionary<string, decimal> { [source] = markup });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(error.GetProperty("fieldErrors").TryGetProperty("sourceMarkupPercents", out _));
        var saved = await client.GetFromJsonAsync<JsonElement>($"/api/teams/{teamId}/pricing");
        Assert.Equal(-5m, saved.GetProperty("sourceMarkupPercents").GetProperty("Walmart").GetDecimal());
    }
}
