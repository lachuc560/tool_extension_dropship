using EbayManager.Api.Integrations.Ebay;

namespace EbayManager.Api.Tests;

public class FakeEbaySellClient : IEbaySellClient
{
    public int CategoryAspectCalls { get; private set; }
    public int CategoryCalls { get; private set; }
    public int CategoryTreeVersionCalls { get; private set; }
    public Dictionary<(string MarketplaceId, string CategoryId), IReadOnlyList<CategoryAspect>> CategoryAspects { get; } = [];
    public string? CategoryTreeVersion { get; set; } = "v1";
    public int? ApplicationTaxonomyFailure { get; set; }
    public int? TaxonomyFailure { get; set; }
    public List<string> TaxonomyTokens { get; } = [];

    private void CheckTaxonomyToken(string token)
    {
        TaxonomyTokens.Add(token);
        if (TaxonomyFailure is not null || (token == "fake-application-token" && ApplicationTaxonomyFailure is not null))
            throw new EbaySellException("Taxonomy unavailable", TaxonomyFailure ?? ApplicationTaxonomyFailure!.Value);
    }

    public Task<string?> GetCategoryTreeVersionAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken)
    {
        CategoryTreeVersionCalls++;
        return Task.FromResult(CategoryTreeVersion);
    }
    private readonly object _gate = new();
    private readonly Dictionary<string, InventoryItemRequest> _inventory = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EbayOffer> _offersById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EbayOffer> _offersBySku = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<RemoteOrder> _orders = [];
    private readonly List<RemoteMessage> _messages = [];
    private readonly Dictionary<string, int?> _conversationUnreadCounts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _conversationsWithoutMessages = new(StringComparer.Ordinal);
    private readonly List<RemotePayout> _payouts = [];
    private readonly List<RemoteTransaction> _transactions = [];
    private int _offerSeq;
    private int _listingSeq;

    public int CreateOfferCalls { get; private set; }
    public int PublishCalls { get; private set; }
    public int UpsertGroupCalls { get; private set; }
    public int PublishGroupCalls { get; private set; }
    public InventoryItemGroupRequest? LastGroupRequest { get; private set; }
    public int UpdateOfferCalls { get; private set; }
    public int UpsertCalls { get; private set; }
    public int SendMessageCalls { get; private set; }
    public int GetConversationMessagesCalls { get; private set; }
    public string? LastSendConversationId { get; private set; }
    public string? LastSendText { get; private set; }
    public bool FailNextPublish { get; set; }
    public bool FailNextUpdate { get; set; }
    public bool TransientFailNext { get; set; }
    public int OrderPageSizeOverride { get; set; }

    public Task UpsertInventoryItemAsync(string accessToken, InventoryItemRequest item, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            UpsertCalls++;
            _inventory[item.Sku] = item;
        }

        return Task.CompletedTask;
    }

    public Task<EbayOffer?> FindOfferBySkuAsync(string accessToken, string sku, string marketplaceId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_offersBySku.TryGetValue($"{marketplaceId}:{sku}", out var offer) ? offer : null);
        }
    }

    public Task<EbayOffer> CreateOfferAsync(string accessToken, CreateOfferRequest request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var key = $"{request.MarketplaceId}:{request.Sku}";
            if (_offersBySku.TryGetValue(key, out var existing))
            {
                return Task.FromResult(existing);
            }

            CreateOfferCalls++;
            _offerSeq++;
            var offer = new EbayOffer
            {
                OfferId = $"offer-{_offerSeq}",
                Sku = request.Sku,
                MarketplaceId = request.MarketplaceId,
                Status = "UNPUBLISHED",
                Price = request.Price,
                Quantity = request.Quantity
            };
            _offersBySku[key] = offer;
            _offersById[offer.OfferId] = offer;
            return Task.FromResult(offer);
        }
    }

    public Task UpdateOfferAsync(string accessToken, string offerId, CreateOfferRequest request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (FailNextUpdate)
            {
                FailNextUpdate = false;
                throw new EbaySellException("Invalid price", 400, errorId: "25002", category: "Request");
            }

            UpdateOfferCalls++;
            if (_offersById.TryGetValue(offerId, out var offer))
            {
                offer.Price = request.Price;
                offer.Quantity = request.Quantity;
            }
        }

        return Task.CompletedTask;
    }

    public Task<PublishOfferResult> PublishOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (TransientFailNext)
            {
                TransientFailNext = false;
                throw new EbaySellException("temporary", 503, isTransient: true);
            }

            if (FailNextPublish)
            {
                FailNextPublish = false;
                throw new EbaySellException("Invalid category", 400, errorId: "25001", category: "Request");
            }

            PublishCalls++;
            if (!_offersById.TryGetValue(offerId, out var offer))
            {
                throw new EbaySellException("offer missing", 404);
            }

            if (!string.IsNullOrWhiteSpace(offer.ListingId))
            {
                return Task.FromResult(new PublishOfferResult { ListingId = offer.ListingId });
            }

            _listingSeq++;
            offer.Status = "PUBLISHED";
            offer.ListingId = $"listing-{_listingSeq}";
            return Task.FromResult(new PublishOfferResult { ListingId = offer.ListingId });
        }
    }

    public Task UpsertInventoryItemGroupAsync(string accessToken, InventoryItemGroupRequest group, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            UpsertGroupCalls++;
            LastGroupRequest = group;
        }

        return Task.CompletedTask;
    }

    public Task<PublishOfferResult> PublishByInventoryItemGroupAsync(string accessToken, string inventoryItemGroupKey, string marketplaceId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            PublishGroupCalls++;
            _listingSeq++;
            return Task.FromResult(new PublishOfferResult { ListingId = $"group-listing-{_listingSeq}" });
        }
    }

    public Task<EbayOffer> GetOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_offersById.TryGetValue(offerId, out var offer))
            {
                throw new EbaySellException("offer missing", 404);
            }

            return Task.FromResult(offer);
        }
    }

    public Task WithdrawOfferAsync(string accessToken, string offerId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_offersById.TryGetValue(offerId, out var offer))
            {
                offer.Status = "ENDED";
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CategoryAspect>> GetCategoryAspectsAsync(
        string accessToken,
        string marketplaceId,
        string categoryId,
        CancellationToken cancellationToken)
    {
        CategoryAspectCalls++;
        CheckTaxonomyToken(accessToken);
        // E4 cấu hình theo market+danh mục; E2 đặt một bộ chung. Ưu tiên cấu hình cụ thể hơn.
        if (CategoryAspects.TryGetValue((marketplaceId, categoryId), out var configured))
            return Task.FromResult(configured);
        if (AspectMetadata is not null) return Task.FromResult(AspectMetadata);
        IReadOnlyList<CategoryAspect> aspects =
        [
            new() { Name = "Brand", Required = true, Usage = "REQUIRED", MaxLength = 65 },
            new() { Name = "Type", Required = true, Usage = "REQUIRED", Mode = "SELECTION_ONLY", Values = ["Widget", "Other"] },
            new() { Name = "Color", Recommended = true, Usage = "RECOMMENDED", Cardinality = "MULTI", EnabledForVariations = true, Values = ["Blue", "Red"] }
        ];
        return Task.FromResult(aspects);
    }

    public IReadOnlyList<CategoryAspect>? AspectMetadata { get; set; }

    public Task<IReadOnlyList<EbayCategorySuggestion>> SuggestCategoriesAsync(string accessToken, string marketplaceId, string query, CancellationToken cancellationToken)
    {
        CheckTaxonomyToken(accessToken);
        if (query == "bulk-parent-first") return Task.FromResult<IReadOnlyList<EbayCategorySuggestion>>([
            new() { CategoryId = "9999", Name = "Parent", Path = "Parent", Leaf = false },
            new() { CategoryId = "1234", Name = "Widgets", Path = "Parent > Widgets", Leaf = true }]);
        if (query == "bulk-one-leaf") return Task.FromResult<IReadOnlyList<EbayCategorySuggestion>>([
            new() { CategoryId = "1234", Name = "Widgets", Path = "Parent > Widgets", Leaf = true }]);

        IReadOnlyList<EbayCategorySuggestion> list =
        [
            new() { CategoryId = "33559", Name = "Mirror Assemblies", Path = "eBay Motors > Parts & Accessories > Car & Truck Parts > Exterior > Mirrors > Mirror Assemblies", Leaf = true },
            new() { CategoryId = "1234", Name = "Widgets", Path = "Business & Industrial > Widgets", Leaf = true }
        ];
        return Task.FromResult(string.IsNullOrWhiteSpace(query) ? (IReadOnlyList<EbayCategorySuggestion>)[] : list);
    }

    // "9999" giả lập danh mục cha (không lá), "0000" giả lập danh mục không tồn tại; còn lại coi là danh mục lá.
    public Task<EbayCategorySuggestion?> GetCategoryAsync(string accessToken, string marketplaceId, string categoryId, CancellationToken cancellationToken)
    {
        CategoryCalls++;
        CheckTaxonomyToken(accessToken);
        return Task.FromResult<EbayCategorySuggestion?>(categoryId switch
        {
            "0000" => null,
            "9999" => new EbayCategorySuggestion { CategoryId = "9999", Name = "Parent", Path = "Parent", Leaf = false },
            _ => new EbayCategorySuggestion { CategoryId = categoryId, Name = $"Category {categoryId}", Path = $"Category {categoryId}", Leaf = true }
        });
    }

    public Task<EbayListingSetup> GetListingSetupAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken)
    {
        var market = string.IsNullOrWhiteSpace(marketplaceId) ? "EBAY_US" : marketplaceId;
        return Task.FromResult(new EbayListingSetup
        {
            MarketplaceId = market,
            Locations =
            [
                new() { Id = "default", Name = "Default warehouse", Enabled = true, Detail = "Austin, TX" }
            ],
            FulfillmentPolicies =
            [
                new() { Id = "ful-1", Name = "Standard shipping", Detail = market }
            ],
            PaymentPolicies =
            [
                new() { Id = "pay-1", Name = "Immediate pay", Detail = market }
            ],
            ReturnPolicies =
            [
                new() { Id = "ret-1", Name = "30-day returns", Detail = market }
            ]
        });
    }

    public Task<EbayListingSetup> BootstrapSandboxListingSetupAsync(string accessToken, string marketplaceId, CancellationToken cancellationToken) =>
        GetListingSetupAsync(accessToken, marketplaceId, cancellationToken);

    public void AddOrders(params RemoteOrder[] orders)
    {
        lock (_gate)
        {
            _orders.AddRange(orders);
        }
    }

    /// <summary>Ảnh listing theo legacyItemId cho GetItemImageByLegacyIdAsync (null value = eBay không trả ảnh).</summary>
    public Dictionary<string, string?> ItemImages { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Shipping fulfillments theo eBay order id cho GetShippingFulfillmentsAsync.</summary>
    public Dictionary<string, List<RemoteShipment>> Shipments { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int ItemImageCalls { get; private set; }
    public int ShippingFulfillmentCalls { get; private set; }
    public bool FailItemImageLookup { get; set; }

    public Task<string?> GetItemImageByLegacyIdAsync(string accessToken, string legacyItemId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ItemImageCalls++;
            if (FailItemImageLookup)
            {
                throw new InvalidOperationException("Browse API không khả dụng (giả lập).");
            }

            return Task.FromResult(ItemImages.TryGetValue(legacyItemId, out var url) ? url : null);
        }
    }

    /// <summary>Tên + ảnh listing theo legacyItemId cho GetItemSummaryByLegacyIdAsync (thiếu key = eBay không tìm thấy).</summary>
    public Dictionary<string, RemoteItemSummary> ItemSummaries { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int ItemSummaryCalls { get; private set; }

    public Task<RemoteItemSummary?> GetItemSummaryByLegacyIdAsync(string accessToken, string legacyItemId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ItemSummaryCalls++;
            return Task.FromResult(ItemSummaries.TryGetValue(legacyItemId, out var summary) ? summary : null);
        }
    }

    /// <summary>Hội thoại mới mở từ Chi tiết đơn: (người mua, listing, nội dung).</summary>
    public List<(string Buyer, string ListingId, string Text)> StartedConversations { get; } = [];

    public Task StartConversationAsync(string accessToken, string otherPartyUsername, string listingId, string messageText, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            StartedConversations.Add((otherPartyUsername, listingId, messageText));
            return Task.CompletedTask;
        }
    }

    /// <summary>Địa chỉ giao hàng theo eBay order id cho GetOrderShipToAsync.</summary>
    public Dictionary<string, RemoteShipTo> ShipTo { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int ShipToCalls { get; private set; }

    public Task<RemoteShipTo?> GetOrderShipToAsync(string accessToken, string orderId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ShipToCalls++;
            return Task.FromResult(ShipTo.TryGetValue(orderId, out var shipTo) ? shipTo : null);
        }
    }

    public Task<IReadOnlyList<RemoteShipment>> GetShippingFulfillmentsAsync(string accessToken, string orderId, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            ShippingFulfillmentCalls++;
            IReadOnlyList<RemoteShipment> result = Shipments.TryGetValue(orderId, out var shipments) ? shipments : [];
            return Task.FromResult(result);
        }
    }

    public void AddMessage(RemoteMessage message)
    {
        lock (_gate)
        {
            _messages.Add(message);
        }
    }

    public void SetConversationUnreadCount(string conversationId, int? unreadCount)
    {
        lock (_gate)
        {
            _conversationUnreadCounts[conversationId] = unreadCount;
        }
    }

    public void ReturnConversationWithoutMessages(string conversationId)
    {
        lock (_gate)
        {
            _conversationsWithoutMessages.Add(conversationId);
        }
    }

    public Task<OrderPage> GetOrdersAsync(
        string accessToken,
        DateTimeOffset modifiedAfter,
        string? offset,
        int limit,
        CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var filtered = _orders
                .Where(o => (o.LastModified ?? o.CreationDate) >= modifiedAfter)
                .OrderBy(o => o.CreationDate)
                .ToList();
            var start = int.TryParse(offset, out var parsed) ? parsed : 0;
            var slice = filtered.Skip(start).Take(limit).ToList();
            var next = start + slice.Count < filtered.Count ? (start + slice.Count).ToString() : null;
            return Task.FromResult(new OrderPage { Orders = slice, NextOffset = next });
        }
    }

    private readonly List<RemoteMessage> _ebayMessages = [];

    public void AddEbayMessage(RemoteMessage message)
    {
        lock (_gate)
        {
            _ebayMessages.Add(message);
        }
    }

    public Task<ConversationPage> GetConversationsAsync(string accessToken, string conversationType, string? offset, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var source = string.Equals(conversationType, "FROM_EBAY", StringComparison.OrdinalIgnoreCase) ? _ebayMessages : _messages;
            var grouped = source
                .GroupBy(m => m.ConversationId)
                .Select(g => new RemoteConversation
                {
                    ConversationId = g.Key,
                    OtherPartyUsername = g.First().BuyerUsername,
                    ItemId = g.First().ItemId,
                    LastModified = g.Max(m => m.SentAt),
                    UnreadCount = _conversationUnreadCounts.GetValueOrDefault(g.Key),
                    Messages = _conversationsWithoutMessages.Contains(g.Key) ? [] : g.ToList()
                })
                .OrderBy(c => c.LastModified)
                .ToList();
            var start = int.TryParse(offset, out var parsed) ? parsed : 0;
            var slice = grouped.Skip(start).Take(limit).ToList();
            var next = start + slice.Count < grouped.Count ? (start + slice.Count).ToString() : null;
            return Task.FromResult(new ConversationPage { Conversations = slice, NextOffset = next });
        }
    }

    public Task<IReadOnlyList<RemoteMessage>> GetConversationMessagesAsync(
        string accessToken,
        string conversationId,
        string? conversationType,
        CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            GetConversationMessagesCalls++;
            return Task.FromResult<IReadOnlyList<RemoteMessage>>(
                _messages.Where(m => m.ConversationId == conversationId).ToList());
        }
    }

    public Task SendMessageAsync(string accessToken, string conversationId, string messageText, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            SendMessageCalls++;
            LastSendConversationId = conversationId;
            LastSendText = messageText;
        }

        return Task.CompletedTask;
    }

    /// <summary>Xóa dữ liệu order/finance giả — gọi đầu test khi cần cô lập tuyệt đối trong cùng class fixture.</summary>
    public void ClearOrdersAndFinance()
    {
        lock (_gate)
        {
            _orders.Clear();
            _payouts.Clear();
            _transactions.Clear();
            ItemImages.Clear();
            Shipments.Clear();
            FailItemImageLookup = false;
        }
    }

    public void AddPayouts(params RemotePayout[] payouts)
    {
        lock (_gate)
        {
            _payouts.AddRange(payouts);
        }
    }

    public void AddTransactions(params RemoteTransaction[] transactions)
    {
        lock (_gate)
        {
            _transactions.AddRange(transactions);
        }
    }

    public Task<PayoutPage> GetPayoutsAsync(string accessToken, DateTimeOffset since, string? offset, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var rows = _payouts.Where(p => p.PayoutDate >= since).OrderBy(p => p.PayoutDate).ToList();
            return Task.FromResult(new PayoutPage { Payouts = rows, NextOffset = null });
        }
    }

    public RemoteFundsSummary? FundsSummary { get; set; }

    public Task<RemoteFundsSummary?> GetSellerFundsSummaryAsync(string accessToken, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(FundsSummary);
        }
    }

    public Task<TransactionPage> GetTransactionsAsync(string accessToken, DateTimeOffset since, string? offset, int limit, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var rows = _transactions.Where(t => t.TransactionDate >= since).OrderBy(t => t.TransactionDate).ToList();
            return Task.FromResult(new TransactionPage { Transactions = rows, NextOffset = null });
        }
    }

}
