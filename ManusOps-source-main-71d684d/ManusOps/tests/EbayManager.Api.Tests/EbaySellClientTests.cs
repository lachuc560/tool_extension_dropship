using System.Net;
using System.Text;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Tests;

public class EbaySellClientTests
{
    private sealed class CaptureHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }
        public IReadOnlyList<string> LastContentLanguages { get; private set; } = [];
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ =>
            new HttpResponseMessage(HttpStatusCode.NoContent);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content is not null)
            {
                LastContentLanguages = request.Content.Headers.ContentLanguage.ToList();
                LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return Responder(request);
        }
    }

    [Fact]
    public async Task UpsertInventoryItem_sets_content_language_on_content_headers_and_omits_null_identifiers()
    {
        var handler = new CaptureHandler();
        var client = new EbaySellClient(
            new HttpClient(handler),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }),
            NullLogger<EbaySellClient>.Instance);

        await client.UpsertInventoryItemAsync("token-123", new InventoryItemRequest
        {
            Sku = "AMZ-B073WJL99W-SBX2",
            Title = "YETI Rambler 20 oz Tumbler",
            Description = "Stainless steel tumbler",
            ImageUrls = ["https://example.com/1.jpg"],
            Aspects = new Dictionary<string, string[]> { ["Brand"] = ["YETI"] },
            Condition = "NEW",
            Availability = 2,
            Brand = "YETI",
            Mpn = null,
            Upc = [],
            Ean = []
        }, CancellationToken.None);

        Assert.NotNull(handler.LastRequest);
        Assert.Contains("en-US", handler.LastContentLanguages);
        Assert.NotNull(handler.LastBody);
        // Không gửi lẻ root brand khi thiếu mpn (tránh lỗi eBay 25002 BrandMPN), vẫn giữ Brand trong aspects.
        Assert.Contains("\"Brand\":[\"YETI\"]", handler.LastBody);
        Assert.DoesNotContain("\"brand\":", handler.LastBody);
        Assert.DoesNotContain("\"mpn\":", handler.LastBody);
        Assert.DoesNotContain("\"upc\":", handler.LastBody);
    }

    [Fact]
    public async Task UpsertInventoryItem_sends_brand_and_mpn_together_when_both_are_present()
    {
        var handler = new CaptureHandler();
        var client = new EbaySellClient(
            new HttpClient(handler),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }),
            NullLogger<EbaySellClient>.Instance);

        await client.UpsertInventoryItemAsync("token-123", new InventoryItemRequest
        {
            Sku = "AMZ-B085TFF7M1-SBX",
            Title = "Logitech C920x HD Pro Webcam",
            Description = "Full HD webcam",
            ImageUrls = ["https://example.com/1.jpg"],
            Aspects = new Dictionary<string, string[]> { ["Brand"] = ["Logitech"] },
            Condition = "NEW",
            Availability = 1,
            Brand = "Logitech",
            Mpn = "960-001257",
            Upc = [],
            Ean = []
        }, CancellationToken.None);

        Assert.NotNull(handler.LastBody);
        Assert.Contains("\"brand\":\"Logitech\"", handler.LastBody);
        Assert.Contains("\"mpn\":\"960-001257\"", handler.LastBody);
    }

    [Fact]
    public async Task Error_mapping_prefers_ebay_long_message_over_vague_short_message()
    {
        var handler = new CaptureHandler
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    """{"errors":[{"errorId":20403,"domain":"API_ACCOUNT","category":"REQUEST","message":"Invalid .","longMessage":"User is not eligible for Business Policy."}]}""",
                    Encoding.UTF8,
                    "application/json")
            }
        };
        var client = new EbaySellClient(
            new HttpClient(handler),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }),
            NullLogger<EbaySellClient>.Instance);

        var ex = await Assert.ThrowsAsync<EbaySellException>(() =>
            client.GetListingSetupAsync("token-123", "EBAY_US", CancellationToken.None));

        Assert.Equal("20403", ex.ErrorId);
        Assert.Equal("User is not eligible for Business Policy.", ex.Message);
    }

    [Fact]
    public async Task InventoryItemGroup_upsert_and_publish_send_varies_by_and_content_language()
    {
        var handler = new CaptureHandler
        {
            Responder = req => req.Method == HttpMethod.Post
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"listingId":"110599999999"}""", Encoding.UTF8, "application/json")
                }
                : new HttpResponseMessage(HttpStatusCode.NoContent)
        };
        var client = new EbaySellClient(
            new HttpClient(handler),
            Options.Create(new EbayAuthOptions { Environment = "Sandbox" }),
            NullLogger<EbaySellClient>.Instance);

        await client.UpsertInventoryItemGroupAsync("token-123", new InventoryItemGroupRequest
        {
            InventoryItemGroupKey = "AMZ-B09XJKF6JN-MV",
            Title = "Unicorn 3rd Birthday Shirt for Toddler Girls",
            Description = "Cotton toddler shirt",
            ImageUrls = ["https://example.com/mauve.jpg"],
            Aspects = new Dictionary<string, string[]> { ["Brand"] = ["Unordinary Toddler"], ["Department"] = ["Girls"] },
            VariantSkus = ["AMZ-B09XJKF6JN-MV-1", "AMZ-B09XJKF6JN-MV-2"],
            Specifications =
            [
                new() { Name = "Color", Values = ["Mauve", "Pink"] },
                new() { Name = "Size", Values = ["3T", "4T"] }
            ],
            AspectsImageVariesBy = ["Color"]
        }, CancellationToken.None);

        Assert.Contains("en-US", handler.LastContentLanguages);
        Assert.Contains("\"variantSKUs\":[\"AMZ-B09XJKF6JN-MV-1\",\"AMZ-B09XJKF6JN-MV-2\"]", handler.LastBody);
        Assert.Contains("\"aspectsImageVariesBy\":[\"Color\"]", handler.LastBody);

        var published = await client.PublishByInventoryItemGroupAsync("token-123", "AMZ-B09XJKF6JN-MV", "EBAY_US", CancellationToken.None);
        Assert.Equal("110599999999", published.ListingId);
    }
}
