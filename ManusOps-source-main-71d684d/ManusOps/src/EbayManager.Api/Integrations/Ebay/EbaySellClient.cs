using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EbayManager.Api.Common.Logging;
using Microsoft.Extensions.Options;

namespace EbayManager.Api.Integrations.Ebay;

public class EbaySellClient : IEbaySellClient
{
    /// <summary>Default category tree của từng marketplace (eBay Taxonomy API). Không rõ → EBAY_US (0).</summary>
    public static string CategoryTreeId(string? marketplaceId) => (marketplaceId ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "EBAY_US" => "0",
        "EBAY_MOTORS_US" => "100",
        "EBAY_CA" => "2",
        "EBAY_GB" => "3",
        "EBAY_AU" => "15",
        "EBAY_AT" => "16",
        "EBAY_BE" => "23",
        "EBAY_FR" => "71",
        "EBAY_DE" => "77",
        "EBAY_IT" => "101",
        "EBAY_NL" => "146",
        "EBAY_ES" => "186",
        "EBAY_CH" => "193",
        "EBAY_HK" => "201",
        "EBAY_IE" => "205",
        "EBAY_PL" => "212",
        "EBAY_SG" => "216",
        "EBAY_MY" => "207",
        "EBAY_PH" => "211",
        "EBAY_TW" => "196",
        _ => "0"
    };

    private readonly HttpClient _http;
    private readonly EbayAuthOptions _options;
    private readonly ILogger<EbaySellClient> _logger;

    public EbaySellClient(HttpClient http, IOptions<EbayAuthOptions> options, ILogger<EbaySellClient> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public Task UpsertInventoryItemAsync(string accessToken, InventoryItemRequest item, CancellationToken cancellationToken)
    {
        // eBay Inventory API coi product.brand và product.mpn là cặp <BrandMPN> đi liền nhau:
        // gửi lẻ 1 trong 2 sẽ bị eBay chặn ở bước publish với lỗi 25002. Brand đơn lẻ đã nằm trong product.aspects["Brand"].
        var hasBrandMpnPair = !string.IsNullOrWhiteSpace(item.Brand) && !string.IsNullOrWhiteSpace(item.Mpn);
        var body = new
        {
            availability = new { shipToLocationAvailability = new { quantity = item.Availability } },
            condition = item.Condition,
            product = new
            {
                title = item.Title,
                description = item.Description,
                imageUrls = item.ImageUrls,
                aspects = item.Aspects,
                brand = hasBrandMpnPair ? item.Brand!.Trim() : null,
                mpn = hasBrandMpnPair ? item.Mpn!.Trim() : null,
                upc = item.Upc.Count > 0 ? item.Upc : null,
                ean = item.Ean.Count > 0 ? item.Ean : null
            }
        };
        return SendAsync(HttpMethod.Put, $"/sell/inventory/v1/inventory_item/{Uri.EscapeDataString(item.Sku)}", accessToken, body, cancellationToken);
    }

    public async Task<EbayOffer?> FindOfferBySkuAsync(string accessToken, string sku, string marketplaceId, CancellationToken cancellationToken)
    {
        var json = await SendAsync(
            HttpMethod.Get,
            $"/sell/inventory/v1/offer?sku={Uri.EscapeDataString(sku)}&marketplace_id={Uri.EscapeDataString(marketplaceId)}",
            accessToken,
            null,
            cancellationToken,
            allowNotFound: true);
        if (json is null || json.Value.ValueKind != JsonValueKind.Object || !json.Value.TryGetProperty("offers", out var offers))
        {
            return null;
        }

        foreach (var offer in offers.EnumerateArray())
        {
            return MapOffer(offer);
        }

        return null;
    }

    public async Task<EbayOffer> CreateOfferAsync(string accessToken, CreateOfferRequest request, CancellationToken cancellationToken)
    {
        var json = await SendAsync(HttpMethod.Post, "/sell/inventory/v1/offer", accessToken, OfferBody(request), cancellationToken);
        var offerId = json?.TryGetProperty("offerId", out var id) == true ? id.GetString() : null;
        if (string.IsNullOrWhiteSpace(offerId))
        {
            throw new EbaySellException("eBay không trả offerId.", 502, isTransient: true);
        }

        return new EbayOffer { OfferId = offerId, Sku = request.Sku, MarketplaceId = request.MarketplaceId, Status = "UNPUBLISHED" };
    }

    public Task UpdateOfferAsync(string accessToken, string offerId, CreateOfferRequest request, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Put, $"/sell/inventory/v1/offer/{Uri.EscapeDataString(offerId)}", accessToken, OfferBody(request), cancellationToken);

    public async Task<PublishOfferResult> PublishOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken)
    {
        var json = await SendAsync(HttpMethod.Post, $"/sell/inventory/v1/offer/{Uri.EscapeDataString(offerId)}/publish", accessToken, new { }, cancellationToken);
        var listingId = json?.TryGetProperty("listingId", out var id) == true ? id.GetString() : null;
        if (string.IsNullOrWhiteSpace(listingId))
        {
            throw new EbaySellException("eBay không trả listingId.", 502, isTransient: true);
        }

        return new PublishOfferResult { ListingId = listingId };
    }

    public Task UpsertInventoryItemGroupAsync(string accessToken, InventoryItemGroupRequest group, CancellationToken cancellationToken)
    {
        var body = new
        {
            title = group.Title,
            description = group.Description,
            imageUrls = group.ImageUrls,
            aspects = group.Aspects.Count > 0 ? group.Aspects : null,
            variantSKUs = group.VariantSkus,
            variesBy = new
            {
                aspectsImageVariesBy = group.AspectsImageVariesBy.Count > 0 ? group.AspectsImageVariesBy : null,
                specifications = group.Specifications.Select(s => new { name = s.Name, values = s.Values }).ToArray()
            }
        };
        return SendAsync(
            HttpMethod.Put,
            $"/sell/inventory/v1/inventory_item_group/{Uri.EscapeDataString(group.InventoryItemGroupKey)}",
            accessToken,
            body,
            cancellationToken);
    }

    public async Task<PublishOfferResult> PublishByInventoryItemGroupAsync(
        string accessToken,
        string inventoryItemGroupKey,
        string marketplaceId,
        CancellationToken cancellationToken)
    {
        var json = await SendAsync(
            HttpMethod.Post,
            "/sell/inventory/v1/offer/publish_by_inventory_item_group",
            accessToken,
            new { inventoryItemGroupKey, marketplaceId },
            cancellationToken);
        var listingId = json?.TryGetProperty("listingId", out var id) == true ? id.GetString() : null;
        if (string.IsNullOrWhiteSpace(listingId))
        {
            throw new EbaySellException("eBay không trả listingId cho nhóm biến thể.", 502, isTransient: true);
        }

        return new PublishOfferResult { ListingId = listingId };
    }

    public async Task<EbayOffer> GetOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken)
    {
        var json = await SendAsync(HttpMethod.Get, $"/sell/inventory/v1/offer/{Uri.EscapeDataString(offerId)}", accessToken, null, cancellationToken);
        if (json is null)
        {
            throw new EbaySellException("Không đọc được offer.", 404);
        }

        return MapOffer(json.Value);
    }

    public Task WithdrawOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, $"/sell/inventory/v1/offer/{Uri.EscapeDataString(offerId)}/withdraw", accessToken, new { }, cancellationToken);

    public async Task<IReadOnlyList<EbayCategorySuggestion>> SuggestCategoriesAsync(
        string accessToken,
        string marketplaceId,
        string query,
        CancellationToken cancellationToken)
    {
        // Taxonomy API chỉ trả danh mục lá cho get_category_suggestions; ancestors đi từ gốc xuống → ghép thành đường dẫn.
        var json = await SendAsync(
            HttpMethod.Get,
            $"/commerce/taxonomy/v1/category_tree/{CategoryTreeId(marketplaceId)}/get_category_suggestions?q={Uri.EscapeDataString(query)}",
            accessToken,
            null,
            cancellationToken,
            allowNotFound: true);
        var list = new List<EbayCategorySuggestion>();
        if (json is null || !json.Value.TryGetProperty("categorySuggestions", out var suggestions))
        {
            return list;
        }

        foreach (var suggestion in suggestions.EnumerateArray())
        {
            if (!suggestion.TryGetProperty("category", out var category)) continue;
            var id = category.TryGetProperty("categoryId", out var idEl) ? idEl.GetString() : null;
            var name = category.TryGetProperty("categoryName", out var nameEl) ? nameEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name)) continue;
            var ancestors = suggestion.TryGetProperty("categoryTreeNodeAncestors", out var anc) && anc.ValueKind == JsonValueKind.Array
                ? anc.EnumerateArray()
                    .Select(a => a.TryGetProperty("categoryName", out var an) ? an.GetString() : null)
                    .Where(a => !string.IsNullOrWhiteSpace(a))
                    .Select(a => a!)
                    .Reverse()
                    .ToList()
                : [];
            list.Add(new EbayCategorySuggestion
            {
                CategoryId = id,
                Name = name,
                Path = string.Join(" > ", ancestors.Append(name)),
                Leaf = true
            });
            if (list.Count >= 10) break;
        }

        return list;
    }

    public async Task<EbayCategorySuggestion?> GetCategoryAsync(
        string accessToken,
        string marketplaceId,
        string categoryId,
        CancellationToken cancellationToken)
    {
        var json = await SendAsync(
            HttpMethod.Get,
            $"/commerce/taxonomy/v1/category_tree/{CategoryTreeId(marketplaceId)}/get_category_subtree?category_id={Uri.EscapeDataString(categoryId)}",
            accessToken,
            null,
            cancellationToken,
            allowNotFound: true);
        if (json is null || !json.Value.TryGetProperty("categorySubtreeNode", out var node) || !node.TryGetProperty("category", out var category))
        {
            return null;
        }

        var hasChildren = node.TryGetProperty("childCategoryTreeNodes", out var children)
            && children.ValueKind == JsonValueKind.Array && children.GetArrayLength() > 0;
        var leafFlag = node.TryGetProperty("leafCategoryTreeNode", out var leaf) && leaf.ValueKind == JsonValueKind.True;
        return new EbayCategorySuggestion
        {
            CategoryId = category.TryGetProperty("categoryId", out var idEl) ? idEl.GetString() ?? categoryId : categoryId,
            Name = category.TryGetProperty("categoryName", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty,
            Path = category.TryGetProperty("categoryName", out var pathEl) ? pathEl.GetString() ?? string.Empty : string.Empty,
            Leaf = leafFlag || !hasChildren
        };
    }

    public async Task<string?> GetCategoryTreeVersionAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken)
    {
        try
        {
            var json = await SendAsync(HttpMethod.Get,
                $"/commerce/taxonomy/v1/get_default_category_tree_id?marketplace_id={Uri.EscapeDataString(marketplaceId)}",
                accessToken, null, cancellationToken);
            return json is { ValueKind: JsonValueKind.Object } && json.Value.TryGetProperty("categoryTreeVersion", out var version)
                ? version.GetString() : null;
        }
        catch (Exception ex) when (ex is EbaySellException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Lỗi kiểm phiên bản không làm mất metadata còn trong TTL; lần sau sẽ kiểm lại.
            return null;
        }
    }

    public async Task<IReadOnlyList<CategoryAspect>> GetCategoryAspectsAsync(
        string accessToken,
        string marketplaceId,
        string categoryId,
        CancellationToken cancellationToken)
    {
        var json = await SendAsync(
            HttpMethod.Get,
            $"/commerce/taxonomy/v1/category_tree/{CategoryTreeId(marketplaceId)}/get_item_aspects_for_category?category_id={Uri.EscapeDataString(categoryId)}",
            accessToken,
            null,
            cancellationToken,
            allowNotFound: true);
        var list = new List<CategoryAspect>();
        if (json is null || !json.Value.TryGetProperty("aspects", out var aspects))
        {
            return list;
        }

        foreach (var aspect in aspects.EnumerateArray())
        {
            var name = aspect.TryGetProperty("localizedAspectName", out var n) ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var constraint = aspect.TryGetProperty("aspectConstraint", out var c) ? c : default;
            var required = constraint.ValueKind == JsonValueKind.Object
                && constraint.TryGetProperty("aspectRequired", out var req)
                && req.ValueKind == JsonValueKind.True;
            var usage = constraint.ValueKind == JsonValueKind.Object && constraint.TryGetProperty("aspectUsage", out var u)
                ? u.GetString()
                : null;
            string ConstraintText(string key, string fallback) => constraint.ValueKind == JsonValueKind.Object
                && constraint.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? fallback : fallback;
            var values = aspect.TryGetProperty("aspectValues", out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.TryGetProperty("localizedValue", out var value) && value.ValueKind == JsonValueKind.String)
                    .Select(x => x.GetProperty("localizedValue").GetString()!).Take(301).ToList()
                : [];
            list.Add(new CategoryAspect
            {
                Name = name,
                Required = required,
                Recommended = string.Equals(usage, "RECOMMENDED", StringComparison.OrdinalIgnoreCase),
                // eBay vẫn có thể trả RECOMMENDED khi aspectRequired=true; cờ bắt buộc được ưu tiên.
                Usage = required ? "REQUIRED" : usage?.ToUpperInvariant() ?? "OPTIONAL",
                Mode = ConstraintText("aspectMode", "FREE_TEXT"),
                Cardinality = ConstraintText("itemToAspectCardinality", "SINGLE"),
                DataType = ConstraintText("aspectDataType", "STRING"),
                MaxLength = constraint.ValueKind == JsonValueKind.Object && constraint.TryGetProperty("aspectMaxLength", out var max)
                    && max.TryGetInt32(out var length) ? length : null,
                EnabledForVariations = constraint.ValueKind == JsonValueKind.Object
                    && constraint.TryGetProperty("aspectEnabledForVariations", out var variations) && variations.ValueKind == JsonValueKind.True,
                // Giữ thứ tự phổ biến của eBay nhưng giới hạn payload cho dropdown.
                Values = values.Take(300).ToList(),
                ValuesTruncated = values.Count > 300
            });
        }

        return list;
    }

    public async Task<EbayListingSetup> GetListingSetupAsync(
        string accessToken,
        string marketplaceId,
        CancellationToken cancellationToken)
    {
        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();
        var fulfillment = await GetPolicyListAsync(
            accessToken,
            $"/sell/account/v1/fulfillment_policy?marketplace_id={Uri.EscapeDataString(market)}",
            "fulfillmentPolicies",
            "fulfillmentPolicyId",
            cancellationToken);
        var payment = await GetPolicyListAsync(
            accessToken,
            $"/sell/account/v1/payment_policy?marketplace_id={Uri.EscapeDataString(market)}",
            "paymentPolicies",
            "paymentPolicyId",
            cancellationToken);
        var returns = await GetPolicyListAsync(
            accessToken,
            $"/sell/account/v1/return_policy?marketplace_id={Uri.EscapeDataString(market)}",
            "returnPolicies",
            "returnPolicyId",
            cancellationToken);
        var locations = await GetInventoryLocationsAsync(accessToken, cancellationToken);
        return new EbayListingSetup
        {
            MarketplaceId = market,
            FulfillmentPolicies = fulfillment,
            PaymentPolicies = payment,
            ReturnPolicies = returns,
            Locations = locations
        };
    }

    public async Task<EbayListingSetup> BootstrapSandboxListingSetupAsync(
        string accessToken,
        string marketplaceId,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(_options.ResolvedEnvironment, "Sandbox", StringComparison.OrdinalIgnoreCase))
        {
            throw new EbaySellException("Chỉ hỗ trợ khởi tạo policy mặc định trên môi trường Sandbox.", 400);
        }

        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId.Trim().ToUpperInvariant();

        // 1. Opt-in Business Policies trên tài khoản TESTUSER_ mới (bỏ qua nếu đã opt-in rồi).
        try
        {
            await SendAsync(
                HttpMethod.Post,
                "/sell/account/v1/program/opt_in",
                accessToken,
                new { programType = "SELLING_POLICY_MANAGEMENT" },
                cancellationToken);
        }
        catch (EbaySellException ex) when (ex.HttpStatus is 400 or 409 && (
            ex.ErrorId is "20402" or "20401"
            || ex.Message.Contains("already", StringComparison.OrdinalIgnoreCase)))
        {
            _logger.LogInformation("eBay Sandbox account already opted into SELLING_POLICY_MANAGEMENT.");
        }

        // 2. Chờ eBay Sandbox cập nhật trạng thái opt-in (thường tức thì hoặc 1-2 giây).
        EbayListingSetup? current = null;
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            try
            {
                current = await GetListingSetupAsync(accessToken, market, cancellationToken);
                break;
            }
            catch (EbaySellException ex) when (attempt < 4 && ex.ErrorId == "20403")
            {
                await Task.Delay(TimeSpan.FromMilliseconds(1500), cancellationToken);
            }
        }

        current ??= await GetListingSetupAsync(accessToken, market, cancellationToken);

        // 3. Tạo Fulfillment Policy mặc định nếu chưa có.
        if (current.FulfillmentPolicies.Count == 0)
        {
            await SendAsync(
                HttpMethod.Post,
                "/sell/account/v1/fulfillment_policy",
                accessToken,
                new
                {
                    name = $"Sandbox Standard Shipping {market}",
                    marketplaceId = market,
                    categoryTypes = new[] { new { name = "ALL_EXCLUDING_MOTORS_VEHICLES" } },
                    handlingTime = new { unit = "DAY", value = 2 },
                    shippingOptions = new[]
                    {
                        new
                        {
                            optionType = "DOMESTIC",
                            costType = "FLAT_RATE",
                            shippingServices = new[]
                            {
                                new
                                {
                                    sortOrder = 1,
                                    shippingCarrierCode = "USPS",
                                    shippingServiceCode = "USPSPriority",
                                    shippingCost = new { value = "0.0", currency = "USD" },
                                    additionalShippingCost = new { value = "0.0", currency = "USD" },
                                    freeShipping = true,
                                    buyerResponsibleForShipping = false,
                                    buyerResponsibleForPickup = false
                                }
                            }
                        }
                    }
                },
                cancellationToken);
        }

        // 4. Tạo Payment Policy mặc định nếu chưa có.
        if (current.PaymentPolicies.Count == 0)
        {
            await SendAsync(
                HttpMethod.Post,
                "/sell/account/v1/payment_policy",
                accessToken,
                new
                {
                    name = $"Sandbox Standard Payment {market}",
                    marketplaceId = market,
                    categoryTypes = new[] { new { name = "ALL_EXCLUDING_MOTORS_VEHICLES" } },
                    immediatePay = false
                },
                cancellationToken);
        }

        // 5. Tạo Return Policy mặc định nếu chưa có.
        if (current.ReturnPolicies.Count == 0)
        {
            await SendAsync(
                HttpMethod.Post,
                "/sell/account/v1/return_policy",
                accessToken,
                new
                {
                    name = $"Sandbox 30-Day Returns {market}",
                    marketplaceId = market,
                    categoryTypes = new[] { new { name = "ALL_EXCLUDING_MOTORS_VEHICLES" } },
                    returnsAccepted = true,
                    returnPeriod = new { value = 30, unit = "DAY" },
                    refundMethod = "MONEY_BACK",
                    returnShippingCostPayer = "BUYER"
                },
                cancellationToken);
        }

        // 6. Tạo Inventory Location mặc định nếu chưa có.
        if (current.Locations.Count == 0)
        {
            await SendAsync(
                HttpMethod.Post,
                "/sell/inventory/v1/location/us-warehouse-1",
                accessToken,
                new
                {
                    name = "US Sandbox Warehouse",
                    location = new
                    {
                        address = new
                        {
                            city = "San Jose",
                            stateOrProvince = "CA",
                            postalCode = "95131",
                            country = "US"
                        }
                    },
                    locationTypes = new[] { "WAREHOUSE" },
                    merchantLocationStatus = "ENABLED"
                },
                cancellationToken);
        }

        return await GetListingSetupAsync(accessToken, market, cancellationToken);
    }

    public async Task<OrderPage> GetOrdersAsync(
        string accessToken,
        DateTimeOffset modifiedAfter,
        string? offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var filter = $"lastmodifieddate:[{modifiedAfter:yyyy-MM-ddTHH:mm:ss.fffZ}..]";
        var path = $"/sell/fulfillment/v1/order?filter={Uri.EscapeDataString(filter)}&limit={limit}";
        if (!string.IsNullOrWhiteSpace(offset))
        {
            path += $"&offset={Uri.EscapeDataString(offset)}";
        }

        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        var page = new OrderPage();
        if (json is null)
        {
            return page;
        }

        if (json.Value.TryGetProperty("next", out var next) && next.ValueKind == JsonValueKind.String)
        {
            var nextUrl = next.GetString();
            if (nextUrl is not null)
            {
                var query = nextUrl.Contains('?') ? nextUrl[(nextUrl.IndexOf('?') + 1)..] : nextUrl;
                foreach (var part in query.Split('&'))
                {
                    if (part.StartsWith("offset=", StringComparison.OrdinalIgnoreCase))
                    {
                        page.NextOffset = Uri.UnescapeDataString(part["offset=".Length..]);
                    }
                }
            }
        }

        if (!json.Value.TryGetProperty("orders", out var orders))
        {
            return page;
        }

        foreach (var order in orders.EnumerateArray())
        {
            page.Orders.Add(MapOrder(order));
        }

        return page;
    }

    public async Task<IReadOnlyList<RemoteShipment>> GetShippingFulfillmentsAsync(
        string accessToken,
        string orderId,
        CancellationToken cancellationToken)
    {
        var path = $"/sell/fulfillment/v1/order/{Uri.EscapeDataString(orderId)}/shipping_fulfillment";
        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        var list = new List<RemoteShipment>();
        if (json is null || json.Value.ValueKind != JsonValueKind.Object
            || !json.Value.TryGetProperty("fulfillments", out var fulfillments)
            || fulfillments.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var fulfillment in fulfillments.EnumerateArray())
        {
            var shipment = new RemoteShipment
            {
                TrackingNumber = fulfillment.TryGetProperty("shipmentTrackingNumber", out var tracking) && tracking.ValueKind == JsonValueKind.String
                    ? tracking.GetString()
                    : null,
                Carrier = fulfillment.TryGetProperty("shippingCarrierCode", out var carrier) && carrier.ValueKind == JsonValueKind.String
                    ? carrier.GetString()
                    : null
            };
            if (fulfillment.TryGetProperty("lineItems", out var shipLines) && shipLines.ValueKind == JsonValueKind.Array)
            {
                foreach (var shipLine in shipLines.EnumerateArray())
                {
                    if (shipLine.TryGetProperty("lineItemId", out var lineId) && lineId.ValueKind == JsonValueKind.String)
                    {
                        var value = lineId.GetString();
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            shipment.LineItemIds.Add(value);
                        }
                    }
                }
            }

            list.Add(shipment);
        }

        return list;
    }

    public async Task<RemoteShipTo?> GetOrderShipToAsync(string accessToken, string orderId, CancellationToken cancellationToken)
    {
        var path = $"/sell/fulfillment/v1/order/{Uri.EscapeDataString(orderId)}";
        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        if (json is null || json.Value.ValueKind != JsonValueKind.Object || FirstShippingStep(json.Value) is not { } step)
        {
            return null;
        }

        var shipTo = step.TryGetProperty("shipTo", out var to) && to.ValueKind == JsonValueKind.Object ? to : default;
        var address = shipTo.ValueKind == JsonValueKind.Object && shipTo.TryGetProperty("contactAddress", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
        string? Addr(string name) => address.ValueKind == JsonValueKind.Object ? ReadString(address, name)?.Trim() : null;
        return new RemoteShipTo
        {
            FullName = shipTo.ValueKind == JsonValueKind.Object ? ReadString(shipTo, "fullName")?.Trim() : null,
            AddressLine1 = Addr("addressLine1"),
            AddressLine2 = Addr("addressLine2"),
            City = Addr("city"),
            StateOrProvince = Addr("stateOrProvince"),
            PostalCode = Addr("postalCode"),
            CountryCode = Addr("countryCode"),
            ShippingServiceCode = ReadString(step, "shippingServiceCode")?.Trim()
        };
    }

    /// <summary>shippingStep của fulfillmentStartInstructions đầu tiên có shipTo (đơn giao hàng thường chỉ có một).</summary>
    private static JsonElement? FirstShippingStep(JsonElement order)
    {
        if (!order.TryGetProperty("fulfillmentStartInstructions", out var instructions) || instructions.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var instruction in instructions.EnumerateArray())
        {
            if (instruction.TryGetProperty("shippingStep", out var step) && step.ValueKind == JsonValueKind.Object && step.TryGetProperty("shipTo", out _))
            {
                return step;
            }
        }

        return null;
    }

    public async Task<string?> GetItemImageByLegacyIdAsync(
        string accessToken,
        string legacyItemId,
        CancellationToken cancellationToken)
    {
        // Browse API (scope api_scope cơ bản) — nguồn ảnh duy nhất vì Fulfillment API không trả ảnh.
        // Listing đã kết thúc có thể 404 → null, UI ẩn ảnh; không được bịa placeholder như ảnh thật.
        var path = $"/buy/browse/v1/item/get_item_by_legacy_id?legacy_item_id={Uri.EscapeDataString(legacyItemId)}";
        JsonElement? json;
        try
        {
            json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        }
        catch (EbaySellException ex) when (ex.HttpStatus == 400)
        {
            // Listing nhiều biến thể (phụ tùng theo đời xe, áo theo size…): get_item_by_legacy_id trả 400 "item group".
            // Nhóm có id dạng v1|<legacyItemId>|0 — lấy ảnh của biến thể đầu tiên.
            var groupPath = $"/buy/browse/v1/item/get_items_by_item_group?item_group_id={Uri.EscapeDataString($"v1|{legacyItemId}|0")}";
            var group = await SendAsync(HttpMethod.Get, groupPath, accessToken, null, cancellationToken, allowNotFound: true);
            if (group is JsonElement g && g.ValueKind == JsonValueKind.Object
                && g.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var fromGroup = ReadItemImage(item);
                    if (fromGroup is not null) return fromGroup;
                }
            }

            _logger.LogWarning("Browse không cho ảnh listing {ItemId}: 400 ở get_item_by_legacy_id và nhóm biến thể cũng không có ảnh.", legacyItemId);
            return null;
        }

        if (json is null || json.Value.ValueKind != JsonValueKind.Object)
        {
            _logger.LogWarning("Browse không tìm thấy listing {ItemId} (404 hoặc rỗng) — listing đã kết thúc/ẩn, hoặc id không phải legacy item id.", legacyItemId);
            return null;
        }

        var url = ReadItemImage(json.Value);
        if (url is null)
        {
            // Ghi tên trường để lần sau không phải đoán payload (không ghi giá trị).
            _logger.LogWarning("Browse trả 200 cho listing {ItemId} nhưng không có ảnh. Trường có: {Keys}",
                legacyItemId, string.Join(",", json.Value.EnumerateObject().Select(p => p.Name)));
        }

        return url;
    }

    public async Task<RemoteItemSummary?> GetItemSummaryByLegacyIdAsync(
        string accessToken,
        string legacyItemId,
        CancellationToken cancellationToken)
    {
        var path = $"/buy/browse/v1/item/get_item_by_legacy_id?legacy_item_id={Uri.EscapeDataString(legacyItemId)}";
        JsonElement? json;
        try
        {
            json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        }
        catch (EbaySellException ex) when (ex.HttpStatus == 400)
        {
            // Listing nhiều biến thể: 400 "item group" — lấy tên + ảnh của biến thể đầu tiên trong nhóm.
            var groupPath = $"/buy/browse/v1/item/get_items_by_item_group?item_group_id={Uri.EscapeDataString($"v1|{legacyItemId}|0")}";
            var group = await SendAsync(HttpMethod.Get, groupPath, accessToken, null, cancellationToken, allowNotFound: true);
            if (group is JsonElement g && g.ValueKind == JsonValueKind.Object
                && g.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var fromGroup = ReadItemSummary(item);
                    if (fromGroup is not null) return fromGroup;
                }
            }

            return null;
        }

        return json is { ValueKind: JsonValueKind.Object } ? ReadItemSummary(json.Value) : null;
    }

    private static RemoteItemSummary? ReadItemSummary(JsonElement item)
    {
        var title = item.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        return string.IsNullOrWhiteSpace(title) ? null : new RemoteItemSummary(title.Trim(), ReadItemImage(item));
    }

    /// <summary>Ảnh của một Item trong Browse API: image.imageUrl → thumbnailImages[0] → additionalImages[0].</summary>
    private static string? ReadItemImage(JsonElement item)
    {
        if (item.TryGetProperty("image", out var image) && image.ValueKind == JsonValueKind.Object
            && image.TryGetProperty("imageUrl", out var url) && url.ValueKind == JsonValueKind.String)
        {
            return url.GetString();
        }

        foreach (var listName in new[] { "thumbnailImages", "additionalImages" })
        {
            if (item.TryGetProperty(listName, out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in list.EnumerateArray())
                {
                    if (entry.TryGetProperty("imageUrl", out var u) && u.ValueKind == JsonValueKind.String)
                    {
                        return u.GetString();
                    }
                }
            }
        }

        return null;
    }

    public async Task<ConversationPage> GetConversationsAsync(
        string accessToken,
        string conversationType,
        string? offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var path = $"/commerce/message/v1/conversation?conversation_type={Uri.EscapeDataString(conversationType)}&limit={limit}";
        if (!string.IsNullOrWhiteSpace(offset))
        {
            path += $"&offset={Uri.EscapeDataString(offset)}";
        }

        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        var page = new ConversationPage();
        if (json is null)
        {
            return page;
        }

        if (json.Value.TryGetProperty("next", out var next) && next.ValueKind == JsonValueKind.String)
        {
            page.NextOffset = OffsetFromUrl(next.GetString());
        }
        else if (json.Value.TryGetProperty("offset", out var current) && current.TryGetInt32(out var start))
        {
            var total = json.Value.TryGetProperty("total", out var totalEl) && totalEl.TryGetInt32(out var t) ? t : 0;
            if (start + limit < total)
            {
                page.NextOffset = (start + limit).ToString();
            }
        }

        if (!json.Value.TryGetProperty("conversations", out var conversations))
        {
            return page;
        }

        foreach (var conversation in conversations.EnumerateArray())
        {
            page.Conversations.Add(MapConversation(conversation));
        }

        return page;
    }

    public async Task<IReadOnlyList<RemoteMessage>> GetConversationMessagesAsync(
        string accessToken,
        string conversationId,
        string? conversationType,
        CancellationToken cancellationToken)
    {
        // eBay bắt buộc query "conversation_type" (snake_case): FROM_MEMBERS hoặc FROM_EBAY.
        // Thiếu là 400 errorId 355017. Không có type từ danh sách thì mặc định FROM_MEMBERS (chat với buyer).
        var type = string.IsNullOrWhiteSpace(conversationType) ? "FROM_MEMBERS" : conversationType.Trim();
        var path = $"/commerce/message/v1/conversation/{Uri.EscapeDataString(conversationId)}" +
                   $"?conversation_type={Uri.EscapeDataString(type)}";

        var json = await SendAsync(
            HttpMethod.Get,
            path,
            accessToken,
            null,
            cancellationToken,
            allowNotFound: true);
        if (json is null)
        {
            return [];
        }

        // GET /conversation/{id} (GetMessagesByConversationIdResponse) KHÔNG có trường conversationId,
        // nên phải gắn id từ tham số; trước đây để rỗng → InboxService gộp mọi khách vào một hội thoại
        // và tạo trùng thư eBay sau mỗi lượt đồng bộ.
        var mapped = MapConversation(json.Value);
        foreach (var message in mapped.Messages)
        {
            message.ConversationId = conversationId;
        }

        return mapped.Messages;
    }

    public Task SendMessageAsync(string accessToken, string conversationId, string messageText, CancellationToken cancellationToken) =>
        SendAsync(
            HttpMethod.Post,
            "/commerce/message/v1/send_message",
            accessToken,
            new { conversationId, messageText },
            cancellationToken);

    public Task StartConversationAsync(string accessToken, string otherPartyUsername, string listingId, string messageText, CancellationToken cancellationToken) =>
        SendAsync(
            HttpMethod.Post,
            "/commerce/message/v1/send_message",
            accessToken,
            new { otherPartyUsername, messageText, reference = new { referenceId = listingId, referenceType = "LISTING" } },
            cancellationToken);

    public async Task<RemoteFundsSummary?> GetSellerFundsSummaryAsync(string accessToken, CancellationToken cancellationToken)
    {
        // Finances API nằm trên host apiz — số dư trọn đời tài khoản do eBay báo, không tự cộng trừ
        var json = await SendAsync(HttpMethod.Get, "/sell/finances/v1/seller_funds_summary", accessToken, null,
            cancellationToken, allowNotFound: true, baseUrl: _options.IdentityBaseUrl);
        if (json is null || json.Value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new RemoteFundsSummary
        {
            TotalFunds = ReadMoney(json.Value, "totalFunds"),
            AvailableFunds = ReadMoney(json.Value, "availableFunds"),
            ProcessingFunds = ReadMoney(json.Value, "processingFunds"),
            OnHoldFunds = ReadMoney(json.Value, "fundsOnHold"),
            Currency = json.Value.TryGetProperty("totalFunds", out var total) && total.ValueKind == JsonValueKind.Object
                ? ReadString(total, "currency")
                : null
        };
    }

    public async Task<PayoutPage> GetPayoutsAsync(string accessToken, DateTimeOffset since, string? offset, int limit, CancellationToken cancellationToken)
    {
        // Finances API nằm trên host apiz.(sandbox.)ebay.com
        var filter = Uri.EscapeDataString($"payoutDate:[{since.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}..]");
        var path = $"/sell/finances/v1/payout?filter={filter}&limit={limit}&sort=payoutDate";
        if (!string.IsNullOrWhiteSpace(offset))
        {
            path += $"&offset={Uri.EscapeDataString(offset)}";
        }

        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true, baseUrl: _options.IdentityBaseUrl);
        var page = new PayoutPage();
        if (json is null || json.Value.ValueKind != JsonValueKind.Object)
        {
            return page;
        }

        if (json.Value.TryGetProperty("payouts", out var payouts) && payouts.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in payouts.EnumerateArray())
            {
                page.Payouts.Add(new RemotePayout
                {
                    PayoutId = p.TryGetProperty("payoutId", out var pid) ? pid.GetString() ?? string.Empty : string.Empty,
                    Status = p.TryGetProperty("payoutStatus", out var st) ? st.GetString() ?? string.Empty : string.Empty,
                    Amount = ReadMoney(p, "amount") ?? 0m,
                    Currency = ReadCurrency(p, "amount") ?? "USD",
                    PayoutDate = p.TryGetProperty("payoutDate", out var pd) && pd.ValueKind == JsonValueKind.String
                        ? DateTimeOffset.Parse(pd.GetString()!, System.Globalization.CultureInfo.InvariantCulture)
                        : DateTimeOffset.UtcNow,
                    TransactionCount = p.TryGetProperty("transactionCount", out var tc) && tc.ValueKind == JsonValueKind.Number ? tc.GetInt32() : 0
                });
            }
        }

        page.NextOffset = ReadNextOffset(json.Value, page.Payouts.Count, limit, offset);
        return page;
    }

    public async Task<TransactionPage> GetTransactionsAsync(string accessToken, DateTimeOffset since, string? offset, int limit, CancellationToken cancellationToken)
    {
        var filter = Uri.EscapeDataString($"transactionDate:[{since.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ}..]");
        var path = $"/sell/finances/v1/transaction?filter={filter}&limit={limit}&sort=transactionDate";
        if (!string.IsNullOrWhiteSpace(offset))
        {
            path += $"&offset={Uri.EscapeDataString(offset)}";
        }

        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true, baseUrl: _options.IdentityBaseUrl);
        var page = new TransactionPage();
        if (json is null || json.Value.ValueKind != JsonValueKind.Object)
        {
            return page;
        }

        if (json.Value.TryGetProperty("transactions", out var rows) && rows.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in rows.EnumerateArray())
            {
                var amount = ReadMoney(t, "amount") ?? 0m;
                var isDebit = t.TryGetProperty("bookingEntry", out var be) && string.Equals(be.GetString(), "DEBIT", StringComparison.OrdinalIgnoreCase);
                var signedAmount = isDebit ? -Math.Abs(amount) : amount;
                page.Transactions.Add(new RemoteTransaction
                {
                    TransactionId = t.TryGetProperty("transactionId", out var tid) ? tid.GetString() ?? string.Empty : string.Empty,
                    PayoutId = t.TryGetProperty("payoutId", out var pid) ? pid.GetString() : null,
                    // Phí quảng cáo (NON_SALE_CHARGE) không có orderId ở gốc — mã đơn nằm trong references[ORDER_ID].
                    // Chỉ đọc references cho phí quảng cáo: khoản riêng khác ghép vào đơn sẽ rời "chi phí cửa hàng" mà không vào phí đơn.
                    OrderId = ReadString(t, "orderId") ?? (IsSeparateAdCharge(t) ? ReadOrderReference(t) : null),
                    TransactionType = t.TryGetProperty("transactionType", out var ty) ? ty.GetString() ?? string.Empty : string.Empty,
                    Amount = signedAmount,
                    TotalFeeAmount = ReadMoney(t, "totalFeeAmount"),
                    // Promoted Listings General: eBay thu thành dòng riêng → phí = −amount (DEBIT dương, hoàn phí CREDIT âm).
                    AdFeeAmount = IsSeparateAdCharge(t) ? -signedAmount : ReadAdFee(t),
                    Currency = ReadCurrency(t, "amount") ?? "USD",
                    TransactionDate = t.TryGetProperty("transactionDate", out var td) && td.ValueKind == JsonValueKind.String
                        ? DateTimeOffset.Parse(td.GetString()!, System.Globalization.CultureInfo.InvariantCulture)
                        : DateTimeOffset.UtcNow,
                    Memo = t.TryGetProperty("transactionMemo", out var memo) ? memo.GetString() : null
                });
            }
        }

        page.NextOffset = ReadNextOffset(json.Value, page.Transactions.Count, limit, offset);
        return page;
    }

    /// <summary>Mã đơn trong references[] (referenceType ORDER_ID) — eBay dùng cho phí quảng cáo và các khoản thu riêng theo đơn.</summary>
    private static string? ReadOrderReference(JsonElement transaction)
    {
        if (!transaction.TryGetProperty("references", out var references) || references.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var reference in references.EnumerateArray())
        {
            if (string.Equals(ReadString(reference, "referenceType"), "ORDER_ID", StringComparison.OrdinalIgnoreCase)
                && ReadString(reference, "referenceId") is { Length: > 0 } orderId)
            {
                return orderId.Trim();
            }
        }

        return null;
    }

    /// <summary>
    /// Phí Promoted Listings General thu thành giao dịch NON_SALE_CHARGE riêng (feeType AD_FEE…), không nằm trong phí của dòng SALE.
    /// Trước 2026-09-29 app bỏ qua nên 6/6 khoản trên Beach Auto Shop bị xếp thành chi phí cửa hàng, đơn quảng cáo luôn "Chưa rõ".
    /// </summary>
    private static bool IsSeparateAdCharge(JsonElement transaction) =>
        string.Equals(ReadString(transaction, "transactionType"), "NON_SALE_CHARGE", StringComparison.OrdinalIgnoreCase)
        && ((ReadString(transaction, "feeType")?.Contains("AD_FEE", StringComparison.OrdinalIgnoreCase) ?? false)
            || (ReadString(transaction, "transactionMemo")?.Contains("Promoted Listings", StringComparison.OrdinalIgnoreCase) ?? false));

    /// <summary>
    /// Tách riêng phí quảng cáo từ breakdown orderLineItems[].marketplaceFees[] của Finances API.
    /// feeType chứa "AD_FEE" (AD_FEE, AD_FEE_STANDARD…) → cộng |amount|. Trả null khi sàn
    /// không gửi breakdown (đừng suy ra 0 — 0 nghĩa là "có breakdown và không có phí ads").
    /// </summary>
    private static decimal? ReadAdFee(JsonElement transaction)
    {
        if (!transaction.TryGetProperty("orderLineItems", out var lines) || lines.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        decimal total = 0m;
        var sawBreakdown = false;
        foreach (var line in lines.EnumerateArray())
        {
            if (!line.TryGetProperty("marketplaceFees", out var fees) || fees.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var fee in fees.EnumerateArray())
            {
                sawBreakdown = true;
                var feeType = fee.TryGetProperty("feeType", out var ft) ? ft.GetString() ?? string.Empty : string.Empty;
                if (feeType.Contains("AD_FEE", StringComparison.OrdinalIgnoreCase))
                {
                    total += Math.Abs(ReadMoney(fee, "amount") ?? 0m);
                }
            }
        }

        return sawBreakdown ? total : null;
    }

    private static decimal? ReadMoney(JsonElement parent, string property)
    {
        if (!parent.TryGetProperty(property, out var node) || node.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (node.TryGetProperty("value", out var value))
        {
            if (value.ValueKind == JsonValueKind.Number)
            {
                return value.GetDecimal();
            }

            if (value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static string? ReadCurrency(JsonElement parent, string property) =>
        parent.TryGetProperty(property, out var node) && node.ValueKind == JsonValueKind.Object && node.TryGetProperty("currency", out var cur)
            ? cur.GetString()
            : null;

    /// <summary>Finances API phân trang bằng href "next" — suy offset kế tiếp từ số dòng đã nhận.</summary>
    private static string? ReadNextOffset(JsonElement root, int received, int limit, string? currentOffset)
    {
        if (!root.TryGetProperty("next", out var next) || next.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(next.GetString()))
        {
            return null;
        }

        var current = int.TryParse(currentOffset, out var parsed) ? parsed : 0;
        return received > 0 && received >= limit ? (current + received).ToString() : null;
    }

    private static string? OffsetFromUrl(string? nextUrl)
    {
        if (string.IsNullOrWhiteSpace(nextUrl))
        {
            return null;
        }

        var query = nextUrl.Contains('?') ? nextUrl[(nextUrl.IndexOf('?') + 1)..] : nextUrl;
        foreach (var part in query.Split('&'))
        {
            if (part.StartsWith("offset=", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(part["offset=".Length..]);
            }
        }

        return null;
    }

    /// <summary>
    /// Ánh xạ theo sơ đồ thật của eBay Commerce Message API v1 (đối chiếu OpenAPI 2026-09-04):
    /// ConversationDetail { conversationId, conversationType, conversationTitle, createdDate, latestMessage,
    /// referenceType/referenceId (LISTING → itemId), unreadCount }; GetMessagesByConversationIdResponse { messages[] };
    /// MessageDetail { messageId, senderUsername, recipientUsername, messageBody, subject, createdDate, readStatus }.
    /// Tên trường cũ (senderUserName, otherPartyUsername, lastModifiedDate, messageText) không tồn tại — giữ làm dự phòng.
    /// </summary>
    private static RemoteConversation MapConversation(JsonElement conversation)
    {
        var referenceType = ReadString(conversation, "referenceType");
        var referenceId = ReadString(conversation, "referenceId");
        var latestMessageDate = conversation.TryGetProperty("latestMessage", out var latest) && latest.ValueKind == JsonValueKind.Object
            ? ReadDate(latest, "createdDate")
            : null;

        var mapped = new RemoteConversation
        {
            ConversationId = ReadString(conversation, "conversationId") ?? string.Empty,
            ConversationType = ReadString(conversation, "conversationType"),
            OtherPartyUsername = ReadString(conversation, "otherPartyUsername")
                ?? ReadNestedString(conversation, "otherParty", "username")
                ?? string.Empty,
            ItemId = string.Equals(referenceType, "LISTING", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(referenceId)
                ? referenceId
                : ReadString(conversation, "itemId") ?? ReadNestedString(conversation, "item", "itemId"),
            UnreadCount = ReadInt32(conversation, "unreadCount"),
            // Mốc "đổi gần nhất" = tin mới nhất; không có thì ngày tạo hội thoại. Trước đây rơi vào UtcNow nên
            // bước "bỏ qua hội thoại không đổi" không bao giờ chạy — mỗi 5 phút kéo lại toàn bộ.
            LastModified = latestMessageDate
                ?? ReadDate(conversation, "lastModifiedDate")
                ?? ReadDate(conversation, "createdDate")
                ?? ReadDate(conversation, "creationDate")
                ?? DateTimeOffset.UtcNow
        };

        if (conversation.TryGetProperty("messages", out var messages) && messages.ValueKind == JsonValueKind.Array)
        {
            foreach (var message in messages.EnumerateArray())
            {
                var sender = ReadString(message, "senderUsername")
                    ?? ReadString(message, "senderUserName")
                    ?? ReadNestedString(message, "sender", "username");
                var mappedMessage = new RemoteMessage
                {
                    MessageId = ReadString(message, "messageId") ?? string.Empty,
                    ConversationId = mapped.ConversationId,
                    SenderUsername = sender,
                    RecipientUsername = ReadString(message, "recipientUsername"),
                    BuyerUsername = sender ?? mapped.OtherPartyUsername,
                    ItemId = mapped.ItemId,
                    Body = ReadString(message, "messageBody") ?? ReadString(message, "messageText") ?? string.Empty,
                    Subject = ReadString(message, "subject"),
                    SentAt = ReadDate(message, "createdDate") ?? ReadDate(message, "creationDate") ?? mapped.LastModified,
                    ReadOnEbay = ReadBool(message, "readStatus"),
                    Direction = "Inbound"
                };
                if (message.TryGetProperty("messageMedia", out var mediaItems) && mediaItems.ValueKind == JsonValueKind.Array)
                {
                    foreach (var media in mediaItems.EnumerateArray())
                    {
                        var type = ReadString(media, "mediaType");
                        var url = ReadString(media, "mediaUrl");
                        if (!string.IsNullOrWhiteSpace(type) && !string.IsNullOrWhiteSpace(url))
                        {
                            mappedMessage.MediaUrls.Add((type, url, ReadString(media, "mediaName")));
                        }
                    }
                }
                mapped.Messages.Add(mappedMessage);
            }
        }

        return mapped;
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? ReadNestedString(JsonElement element, string parent, string name) =>
        element.TryGetProperty(parent, out var nested) && nested.ValueKind == JsonValueKind.Object
            ? ReadString(nested, name)
            : null;

    private static DateTimeOffset? ReadDate(JsonElement element, string name) =>
        ReadString(element, name) is string raw && DateTimeOffset.TryParse(raw, out var dt) ? dt : null;

    private static bool? ReadBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
                ? value.GetBoolean()
                : null;

    private static int? ReadInt32(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var parsed)
                ? parsed
                : null;

    private static object OfferBody(CreateOfferRequest request) => new
    {
        sku = request.Sku,
        marketplaceId = request.MarketplaceId,
        format = request.Format,
        listingDescription = request.ListingDescription,
        availableQuantity = request.Quantity,
        categoryId = request.CategoryId,
        merchantLocationKey = request.MerchantLocationKey,
        pricingSummary = new { price = new { value = request.Price.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), currency = request.Currency } },
        listingPolicies = new
        {
            fulfillmentPolicyId = request.FulfillmentPolicyId,
            paymentPolicyId = request.PaymentPolicyId,
            returnPolicyId = request.ReturnPolicyId
        }
    };

    private static EbayOffer MapOffer(JsonElement offer) => new()
    {
        OfferId = offer.TryGetProperty("offerId", out var id) ? id.GetString() ?? string.Empty : string.Empty,
        Sku = offer.TryGetProperty("sku", out var sku) ? sku.GetString() ?? string.Empty : string.Empty,
        MarketplaceId = offer.TryGetProperty("marketplaceId", out var market) ? market.GetString() ?? "EBAY_US" : "EBAY_US",
        Status = offer.TryGetProperty("status", out var status) ? status.GetString() ?? "UNPUBLISHED" : "UNPUBLISHED",
        ListingId = offer.TryGetProperty("listing", out var listing) && listing.TryGetProperty("listingId", out var listingId)
            ? listingId.GetString()
            : offer.TryGetProperty("listingId", out var direct) ? direct.GetString() : null
    };

    private static RemoteOrder MapOrder(JsonElement order)
    {
        var mapped = new RemoteOrder
        {
            OrderId = order.TryGetProperty("orderId", out var id) ? id.GetString() ?? string.Empty : string.Empty,
            SalesRecordReference = order.TryGetProperty("salesRecordReference", out var salesRecord)
                ? salesRecord.ValueKind switch
                {
                    JsonValueKind.String => salesRecord.GetString(),
                    JsonValueKind.Number => salesRecord.GetRawText(),
                    _ => null
                }
                : null,
            TotalMarketplaceFee = ReadMoney(order, "totalMarketplaceFee"),
            BuyerUsername = order.TryGetProperty("buyer", out var buyer) && buyer.TryGetProperty("username", out var name)
                ? name.GetString()
                : null,
            CreationDate = order.TryGetProperty("creationDate", out var created) && DateTimeOffset.TryParse(created.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt)
                ? dt
                : DateTimeOffset.UtcNow,
            LastModified = order.TryGetProperty("lastModifiedDate", out var modified) && DateTimeOffset.TryParse(modified.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var md)
                ? md
                : null
        };
        if (order.TryGetProperty("pricingSummary", out var pricing))
        {
            if (pricing.TryGetProperty("total", out var total))
            {
                if (total.TryGetProperty("value", out var value) && decimal.TryParse(value.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount))
                {
                    mapped.Total = amount;
                }

                mapped.Currency = total.TryGetProperty("currency", out var currency) ? currency.GetString() ?? "USD" : "USD";
            }

            mapped.ItemSubtotal = ReadMoney(pricing, "priceSubtotal");
            mapped.ShippingPaidByBuyer = ReadMoney(pricing, "deliveryCost");
            mapped.TaxCollected = ReadMoney(pricing, "tax");
            mapped.Discount = ReadMoney(pricing, "priceDiscount");
        }

        if (order.TryGetProperty("paymentSummary", out var paymentSummary)
            && paymentSummary.ValueKind == JsonValueKind.Object
            && paymentSummary.TryGetProperty("payments", out var payments)
            && payments.ValueKind == JsonValueKind.Array)
        {
            var holdTotal = 0m;
            var hasHoldAmount = false;
            foreach (var payment in payments.EnumerateArray())
            {
                // Ngày thanh toán (cột "Ngày thanh toán" kiểu Seller Hub): lấy mốc sớm nhất.
                if (payment.TryGetProperty("paymentDate", out var paidEl) && paidEl.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(paidEl.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var paidAt)
                    && (mapped.PaidAt is null || paidAt < mapped.PaidAt))
                {
                    mapped.PaidAt = paidAt;
                }

                if (payment.TryGetProperty("paymentHolds", out var holds) && holds.ValueKind == JsonValueKind.Array)
                {
                    foreach (var hold in holds.EnumerateArray())
                    {
                        if (mapped.PaymentHoldReason is null && ReadString(hold, "holdReason") is string reason)
                        {
                            mapped.PaymentHoldReason = reason;
                        }
                        if (ReadMoney(hold, "holdAmount") is decimal amount)
                        {
                            holdTotal += amount;
                            hasHoldAmount = true;
                        }
                        var expectedRelease = ReadDate(hold, "expectedReleaseDate");
                        if (expectedRelease is not null && (mapped.PaymentHoldExpectedRelease is null || expectedRelease > mapped.PaymentHoldExpectedRelease))
                        {
                            mapped.PaymentHoldExpectedRelease = expectedRelease;
                            mapped.PaymentHoldState = ReadString(hold, "holdState");
                        }
                        else if (mapped.PaymentHoldState is null)
                        {
                            mapped.PaymentHoldState = ReadString(hold, "holdState");
                        }
                    }
                }
            }
            mapped.PaymentHoldAmount = hasHoldAmount ? holdTotal : null;
        }

        mapped.PaymentStatus = order.TryGetProperty("orderPaymentStatus", out var pay) ? pay.GetString() ?? "UNKNOWN" : "UNKNOWN";
        if (order.TryGetProperty("cancelStatus", out var cancel)
            && cancel.TryGetProperty("cancelState", out var cancelState)
            && cancelState.ValueKind == JsonValueKind.String)
        {
            var state = cancelState.GetString();
            // NONE_REQUESTED = không có gì — chỉ lưu khi thực sự có yêu cầu/đã hủy
            mapped.CancelState = string.Equals(state, "NONE_REQUESTED", StringComparison.OrdinalIgnoreCase) ? null : state;
        }

        mapped.FulfillmentStatus = order.TryGetProperty("orderFulfillmentStatus", out var ful) ? ful.GetString() ?? "UNKNOWN" : "UNKNOWN";

        // Có fulfillmentHrefs = đơn đã có ít nhất một shipment → mới đáng gọi shipping_fulfillment
        mapped.HasFulfillments = order.TryGetProperty("fulfillmentHrefs", out var hrefs)
            && hrefs.ValueKind == JsonValueKind.Array && hrefs.GetArrayLength() > 0;

        // Chỉ lấy tên, ZIP, thành phố, bang và dịch vụ vận chuyển — địa chỉ đầy đủ đọc trực tiếp lúc mở Chi tiết đơn, không lưu DB.
        if (FirstShippingStep(order) is { } step && step.TryGetProperty("shipTo", out var shipTo))
        {
            mapped.ShippingSummary = ReadString(step, "shippingServiceCode")?.Trim();
            // Tên người nhận hiện cạnh username như Seller Hub; vẫn không lưu địa chỉ đầy đủ.
            if (shipTo.TryGetProperty("fullName", out var fullName) && fullName.ValueKind == JsonValueKind.String)
            {
                mapped.BuyerName = fullName.GetString();
            }
            if (shipTo.TryGetProperty("contactAddress", out var address) && address.ValueKind == JsonValueKind.Object)
            {
                if (address.TryGetProperty("postalCode", out var postal) && postal.ValueKind == JsonValueKind.String)
                {
                    mapped.ShipToPostalCode = postal.GetString();
                }
                // Chỉ thành phố + bang cho danh sách đơn (ZIP + thành phố); không đọc addressLine1/2.
                mapped.ShipToCity = ReadString(address, "city")?.Trim();
                mapped.ShipToState = ReadString(address, "stateOrProvince")?.Trim();
            }
        }

        // Ghi chú người mua lúc thanh toán (Seller Hub hiện thành dải vàng "Buyer's note").
        if (order.TryGetProperty("buyerCheckoutNotes", out var checkoutNotes) && checkoutNotes.ValueKind == JsonValueKind.String)
        {
            var note = checkoutNotes.GetString()?.Trim();
            mapped.BuyerCheckoutNote = string.IsNullOrEmpty(note) ? null : note;
        }

        if (order.TryGetProperty("lineItems", out var lines))
        {
            var lineIndex = 0;
            foreach (var line in lines.EnumerateArray())
            {
                lineIndex++;
                // Thiếu lineItemId: dùng khoá ổn định theo đơn + thứ tự, không phải Guid mới mỗi lần sync (tránh nhân đôi dòng).
                var fallbackLineId = $"{mapped.OrderId}-line-{lineIndex}";
                var variationSummary = line.TryGetProperty("variationAspects", out var aspects) && aspects.ValueKind == JsonValueKind.Array
                    ? string.Join(" · ", aspects.EnumerateArray()
                        .Select(aspect => (Name: ReadString(aspect, "name")?.Trim(), Value: ReadString(aspect, "value")?.Trim()))
                        .Where(aspect => !string.IsNullOrWhiteSpace(aspect.Name) && !string.IsNullOrWhiteSpace(aspect.Value))
                        .Select(aspect => $"{aspect.Name}: {aspect.Value}"))
                    : null;
                mapped.Lines.Add(new RemoteOrderLine
                {
                    LineItemId = line.TryGetProperty("lineItemId", out var lid) && !string.IsNullOrWhiteSpace(lid.GetString()) ? lid.GetString()! : fallbackLineId,
                    Sku = line.TryGetProperty("sku", out var sku) ? sku.GetString() : null,
                    Title = line.TryGetProperty("title", out var title) ? title.GetString() ?? string.Empty : string.Empty,
                    Quantity = line.TryGetProperty("quantity", out var qty) ? qty.GetInt32() : 1,
                    Price = line.TryGetProperty("lineItemCost", out var cost) && cost.TryGetProperty("value", out var cv) && decimal.TryParse(cv.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var price)
                        ? price
                        : 0,
                    SoldViaAdCampaign = line.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object
                        && ReadBool(properties, "soldViaAdCampaign") == true,
                    VariationSummary = string.IsNullOrWhiteSpace(variationSummary) ? null : variationSummary[..Math.Min(variationSummary.Length, 500)],
                    ItemId = line.TryGetProperty("legacyItemId", out var legacy) && legacy.ValueKind == JsonValueKind.String
                        ? legacy.GetString()
                        : null
                });

                // SLA: shipBy sớm nhất, deliverBy muộn nhất trong các line
                if (line.TryGetProperty("lineItemFulfillmentInstructions", out var instructions))
                {
                    if (instructions.TryGetProperty("shipByDate", out var shipBy)
                        && DateTimeOffset.TryParse(shipBy.GetString(), out var shipByDate)
                        && (mapped.ShipByDate is null || shipByDate < mapped.ShipByDate))
                    {
                        mapped.ShipByDate = shipByDate;
                    }

                    if (instructions.TryGetProperty("maxEstimatedDeliveryDate", out var deliverBy)
                        && DateTimeOffset.TryParse(deliverBy.GetString(), out var deliverByDate)
                        && (mapped.DeliverByDate is null || deliverByDate > mapped.DeliverByDate))
                    {
                        mapped.DeliverByDate = deliverByDate;
                    }
                }
            }
        }

        return mapped;
    }

    private async Task<IReadOnlyList<EbayNamedOption>> GetPolicyListAsync(
        string accessToken,
        string path,
        string arrayName,
        string idProperty,
        CancellationToken cancellationToken)
    {
        var json = await SendAsync(HttpMethod.Get, path, accessToken, null, cancellationToken, allowNotFound: true);
        var list = new List<EbayNamedOption>();
        if (json is null || json.Value.ValueKind != JsonValueKind.Object || !json.Value.TryGetProperty(arrayName, out var items))
        {
            return list;
        }

        foreach (var item in items.EnumerateArray())
        {
            var id = item.TryGetProperty(idProperty, out var idEl) ? idEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : id;
            list.Add(new EbayNamedOption
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(name) ? id : name,
                Enabled = true,
                Detail = item.TryGetProperty("marketplaceId", out var market) ? market.GetString() : null
            });
        }

        return list;
    }

    private async Task<IReadOnlyList<EbayNamedOption>> GetInventoryLocationsAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        var json = await SendAsync(
            HttpMethod.Get,
            "/sell/inventory/v1/location",
            accessToken,
            null,
            cancellationToken,
            allowNotFound: true);
        var list = new List<EbayNamedOption>();
        if (json is null || json.Value.ValueKind != JsonValueKind.Object || !json.Value.TryGetProperty("locations", out var items))
        {
            return list;
        }

        foreach (var item in items.EnumerateArray())
        {
            var key = item.TryGetProperty("merchantLocationKey", out var keyEl) ? keyEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            var status = item.TryGetProperty("merchantLocationStatus", out var statusEl) ? statusEl.GetString() : "ENABLED";
            var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : key;
            list.Add(new EbayNamedOption
            {
                Id = key,
                Name = string.IsNullOrWhiteSpace(name) ? key : name,
                Enabled = string.Equals(status, "ENABLED", StringComparison.OrdinalIgnoreCase),
                Detail = FormatAddress(item)
            });
        }

        return list;
    }

    private static string? FormatAddress(JsonElement location)
    {
        if (!location.TryGetProperty("location", out var loc) || loc.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!loc.TryGetProperty("address", out var address) || address.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var parts = new[]
        {
            address.TryGetProperty("city", out var city) ? city.GetString() : null,
            address.TryGetProperty("stateOrProvince", out var state) ? state.GetString() : null,
            address.TryGetProperty("postalCode", out var zip) ? zip.GetString() : null,
            address.TryGetProperty("country", out var country) ? country.GetString() : null
        };
        var text = string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static readonly JsonSerializerOptions RequestJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private async Task<JsonElement?> SendAsync(
        HttpMethod method,
        string path,
        string accessToken,
        object? body,
        CancellationToken cancellationToken,
        bool allowNotFound = false,
        string? baseUrl = null)
    {
        using var request = new HttpRequestMessage(method, (baseUrl ?? _options.ApiBaseUrl) + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.AcceptLanguage.ParseAdd("en-US");
        if (body is not null)
        {
            var content = new StringContent(JsonSerializer.Serialize(body, RequestJsonOptions), Encoding.UTF8, "application/json");
            // Trong .NET HttpClient, Content-Language là Content Header (request.Headers.TryAddWithoutValidation bị bỏ qua và eBay báo lỗi 25709).
            content.Headers.ContentLanguage.Add("en-US");
            request.Content = content;
        }

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            var safe = SensitiveDataRedactor.Redact(raw);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && allowNotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("eBay {Method} {Path} failed {Status} {Body}", method, path, (int)response.StatusCode, safe);
                throw MapError((int)response.StatusCode, raw);
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.Clone();
        }
        catch (EbaySellException)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            throw new EbaySellException("eBay hết thời gian chờ.", 408, isTransient: true);
        }
        catch (HttpRequestException)
        {
            throw new EbaySellException("Không kết nối được eBay.", 503, isTransient: true);
        }
    }

    private static EbaySellException MapError(int status, string raw)
    {
        string? errorId = null;
        string? domain = null;
        string? category = null;
        string? field = null;
        var message = "eBay từ chối yêu cầu.";
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.GetArrayLength() > 0)
            {
                var first = errors[0];
                errorId = first.TryGetProperty("errorId", out var id) ? id.ToString() : null;
                domain = first.TryGetProperty("domain", out var d) ? d.GetString() : null;
                category = first.TryGetProperty("category", out var c) ? c.GetString() : null;
                var shortMessage = first.TryGetProperty("message", out var m) ? m.GetString() : null;
                var longMessage = first.TryGetProperty("longMessage", out var lm) ? lm.GetString() : null;
                if (!string.IsNullOrWhiteSpace(longMessage) && (string.IsNullOrWhiteSpace(shortMessage) || longMessage.Length > shortMessage.Length))
                {
                    message = longMessage;
                }
                else if (!string.IsNullOrWhiteSpace(shortMessage))
                {
                    message = shortMessage;
                }
                if (first.TryGetProperty("parameters", out var parameters))
                {
                    foreach (var p in parameters.EnumerateArray())
                    {
                        if (p.TryGetProperty("name", out var n) && n.GetString() == "field")
                        {
                            field = p.TryGetProperty("value", out var v) ? v.GetString() : field;
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            // keep default message
        }

        var transient = status == 429 || status >= 500 || status == 408;
        return new EbaySellException(message, status, errorId, domain, category, field, transient);
    }
}
