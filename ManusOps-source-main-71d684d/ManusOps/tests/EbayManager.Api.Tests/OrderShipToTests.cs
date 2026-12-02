using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

/// <summary>OD.5 (Minsu 2026-09-29): Chi tiết đơn hiện tên + địa chỉ đầy đủ để đối chiếu — đọc trực tiếp từ eBay, không lưu số nhà/đường.</summary>
public class OrderShipToTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public OrderShipToTests(CustomWebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task GetOrder_fixture_reads_full_address_and_shipping_service()
    {
        const string fixture = """
            {"orderId":"20-15208-25610","fulfillmentStartInstructions":[{"shippingStep":{"shippingServiceCode":"USPSGroundAdvantage",
              "shipTo":{"fullName":" Ricardo Corigliano ","contactAddress":{"addressLine1":"1 Main St","addressLine2":"Apt 4","city":"Harbor City","stateOrProvince":"CA","postalCode":"90710-2620","countryCode":"US"}}}}]}
            """;
        var client = new EbaySellClient(new HttpClient(new JsonHandler(fixture)),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }), NullLogger<EbaySellClient>.Instance);

        var shipTo = await client.GetOrderShipToAsync("fixture-token", "20-15208-25610", default);

        Assert.NotNull(shipTo);
        Assert.Equal("Ricardo Corigliano", shipTo.FullName);
        Assert.Equal("1 Main St", shipTo.AddressLine1);
        Assert.Equal("Apt 4", shipTo.AddressLine2);
        Assert.Equal("Harbor City", shipTo.City);
        Assert.Equal("CA", shipTo.StateOrProvince);
        Assert.Equal("90710-2620", shipTo.PostalCode);
        Assert.Equal("US", shipTo.CountryCode);
        Assert.Equal("USPSGroundAdvantage", shipTo.ShippingServiceCode);
    }

    [Fact]
    public async Task GetOrders_fixture_keeps_shipping_service_code_as_summary()
    {
        const string fixture = """
            {"orders":[{"orderId":"svc-1","creationDate":"2026-09-29T02:34:00Z",
              "fulfillmentStartInstructions":[{"shippingStep":{"shippingServiceCode":"ShippingMethodStandard","shipTo":{"fullName":"A","contactAddress":{"addressLine1":"1 Main St","city":"Harbor City","stateOrProvince":"CA","postalCode":"90710"}}}}],
              "lineItems":[]}]}
            """;
        var client = new EbaySellClient(new HttpClient(new JsonHandler(fixture)),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }), NullLogger<EbaySellClient>.Instance);

        var order = Assert.Single((await client.GetOrdersAsync("fixture-token", DateTimeOffset.Parse("2026-09-01T00:00:00Z"), null, 100, default)).Orders);

        Assert.Equal("ShippingMethodStandard", order.ShippingSummary);
        Assert.Equal("Harbor City", order.ShipToCity);
    }

    [Fact]
    public async Task Ship_to_endpoint_reads_eBay_live_and_nothing_is_stored()
    {
        var (client, _, _, accountId) = await TestAuth.SeedListingContextAsync(_factory);
        _factory.FakeSell.AddOrders(new RemoteOrder
        {
            OrderId = "shipto-1", BuyerUsername = "riccorig-0", BuyerName = "Ricardo Corigliano", Total = 32.98m, Currency = "USD",
            PaymentStatus = "PAID", FulfillmentStatus = "NOT_STARTED", ShipToPostalCode = "90710-2620", ShipToCity = "Harbor City", ShipToState = "CA",
            CreationDate = DateTimeOffset.UtcNow.AddHours(-2), LastModified = DateTimeOffset.UtcNow,
            Lines = [new RemoteOrderLine { LineItemId = "shipto-1-1", Title = "x", Quantity = 1, Price = 32.98m }]
        });
        _factory.FakeSell.ShipTo["shipto-1"] = new RemoteShipTo
        {
            FullName = "Ricardo Corigliano", AddressLine1 = "1 Main St", City = "Harbor City", StateOrProvince = "CA",
            PostalCode = "90710-2620", CountryCode = "US", ShippingServiceCode = "USPSGroundAdvantage"
        };
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.EbayAccounts.FirstAsync(a => a.Id == accountId);
            await scope.ServiceProvider.GetRequiredService<OrderService>().SyncAccountAsync(account, CancellationToken.None);
        }
        var list = await client.GetFromJsonAsync<JsonElement>("/api/orders");
        var id = list.EnumerateArray().First(o => o.GetProperty("ebayOrderId").GetString() == "shipto-1").GetProperty("id").GetGuid();

        var response = await client.GetAsync($"/api/orders/{id}/ship-to");
        response.EnsureSuccessStatusCode();
        var dto = await response.Content.ReadFromJsonAsync<JsonElement>(TestAuth.Json);
        Assert.Equal("1 Main St", dto.GetProperty("addressLine1").GetString());
        Assert.Equal("USPSGroundAdvantage", dto.GetProperty("shippingServiceCode").GetString());

        // Đơn không có địa chỉ trên eBay → 404 rõ ràng, trang hiện ZIP + thành phố đã lưu.
        _factory.FakeSell.ShipTo.Remove("shipto-1");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/orders/{id}/ship-to")).StatusCode);

        // Chi tiết đơn thường không mang số nhà/đường.
        var detail = await client.GetStringAsync($"/api/orders/{id}");
        Assert.DoesNotContain("1 Main St", detail);
    }

    private sealed class JsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
    }
}
