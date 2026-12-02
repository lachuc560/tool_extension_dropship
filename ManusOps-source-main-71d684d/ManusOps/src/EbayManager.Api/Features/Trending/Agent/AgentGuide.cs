namespace EbayManager.Api.Features.Trending.Agent;

/// <summary>Hướng dẫn markdown cho AI agent tại GET /api/agent/guide (không chứa bí mật — khóa do Minsu tự dán vào agent).</summary>
public static class AgentGuide
{
    /// <summary>
    /// Truy vấn UnifiedSearch NGUYÊN VĂN như trang Seller Hub gửi (chụp 2026-10-11). eBay chỉ nhận đúng văn bản này (sửa / rút gọn → 502);
    /// agent chỉ đổi biến (keyword, khoảng ngày, số listing).
    /// </summary>
    public const string TerapeakQuery = "query UnifiedSearch(\n  $terapeakResearchInput: TerapeakResearchInput!,\n  $terapeakListingInput: TerapeakListingInput!,\n  $activeResearchInput: ActiveListingsResearchInput!,\n  $activeSearchInput: SearchListingsInput!,\n  $includeSoldAggregates: Boolean!,\n  $includeActiveListingCount: Boolean!,\n  $includeActiveAggregates: Boolean!,\n  $includeSoldSearchResults: Boolean!,\n  $includeActiveSearchResults: Boolean!,\n  $includeActiveSearch: Boolean!\n) {\n  terapeakResearch(input: $terapeakResearchInput) @include(if: $includeSoldAggregates) {\n    summary {\n      dataQuality {\n        resultsTruncated {\n          truncationLimit\n        }\n      }\n      soldPrice {\n        avgPrice { amount currency }\n        percentage\n        priorAvgPrice { amount currency }\n      }\n      priceRange {\n        minPrice { amount currency }\n        maxPrice { amount currency }\n      }\n      avgShipping { amount currency }\n      freeShippingPercent\n      itemSoldCount\n      unsoldListingsCount\n      soldListingsCount\n      sellerCount\n      totalRevenue { amount currency }\n    }\n  }\n  activeListingsResearch(input: $activeResearchInput) @include(if: $includeActiveListingCount) {\n    summary {\n      uniqueListingCount\n    }\n  }\n  soldSearchResults: terapeakResearch(input: $terapeakResearchInput) @include(if: $includeSoldSearchResults) {\n    listingMetrics(input: $terapeakListingInput) {\n      nextPageAvailable\n      listings {\n        bidCount\n        buyingFormat\n        itemSoldCount\n        itemOnHold\n        lastSoldDateTime\n        listing {\n          id\n          title\n          image { url }\n        }\n        listingReference {\n          listing {\n            listingLifecycle {\n              actualEndAt\n            }\n          }\n        }\n        avgSoldPrice { amount currency }\n        avgShipping { amount currency }\n        totalSales { amount currency }\n        freeShippingPercent\n        emsShippingPercent\n      }\n    }\n  }\n  activeTabAggregates: activeListingsResearch(input: $activeResearchInput) @include(if: $includeActiveAggregates) {\n    summary {\n      listingCount\n      uniqueListingCount\n      averageListingPrice { amount currency }\n      averageShippingPrice { amount currency }\n      freeShippingPercentage\n      promotedListingsPercentage\n    }\n  }\n  activeSearchResults: searchListings(listingInput: $activeSearchInput) @include(if: $includeActiveSearch) {\n    searchListingsMetrics @include(if: $includeActiveAggregates) {\n      itemsPriceRange {\n        minPrice {\n          converted { value currency }\n        }\n        maxPrice {\n          converted { value currency }\n        }\n      }\n    }\n    diagnostic @include(if: $includeActiveSearchResults) {\n      key\n      message\n    }\n    paginationOutput @include(if: $includeActiveSearchResults) {\n      nextCursor\n      previousCursor\n    }\n    listings @include(if: $includeActiveSearchResults) {\n      listingId\n      searchIndexData {\n        fullCalculatedShipping {\n          shipCost {\n            amount\n            currency\n          }\n        }\n        zoomGuid\n        title\n        currentPrice { amount currency }\n        buyerFixedShippingCost { amount currency }\n        listingFormat\n        bids\n        watchCount\n        isPromotedListing\n        startTime\n      }\n    }\n  }\n}";

    public static string Build(string baseUrl) => $$"""
        # ManusOps — hướng dẫn cho AI agent (Muse / Grokbot)

        Bạn giúp đội dropship eBay (thị trường US) tìm **sản phẩm và keyword nên bán ngay**. Máy chủ ManusOps tự quét ZIK Analytics
        liên tục; bạn bổ sung việc máy chủ không làm được: tra **Terapeak** (bằng trình duyệt đã đăng nhập eBay), tìm **hàng nguồn Amazon**,
        và **đề xuất** keyword / seller / sản phẩm mới.

        ## Luật bắt buộc
        1. Bạn chỉ **đề xuất**. Sản phẩm bạn gửi nằm ở "Agent đề xuất" cho tới khi Admin / seller được chỉ định duyệt. Không có API nào để
           bạn chọn, nhập, đăng hay sửa listing — đừng tìm cách làm việc đó.
        2. Không vượt captcha / kiểm tra người thật. Gặp captcha, bị đăng xuất hay bị giới hạn tốc độ: trả các việc đang giữ (`release`) và dừng tới khi người xử lý / hết giới hạn.
        3. Giữ nhịp: Terapeak tối đa 1 lệnh / 10 giây; Amazon tối đa 1 trang / 5 giây.
        4. Không gửi mật khẩu, cookie, token vào API này.

        ## Gọi API
        - Gốc: `{{baseUrl}}/api/agent`
        - Header: `X-Api-Key: <khóa agent Minsu đã đưa bạn>` và `Content-Type: application/json`.
        - Lỗi trả JSON `{ "message", "code" }`. 401 = khóa sai/thu hồi; 403 = khóa không có quyền; 409 = việc không còn do bạn giữ; 429 = chạm trần ngày.

        | Lệnh | Việc |
        |---|---|
        | `GET /me` | Tên khóa, đếm hôm nay, trần, số việc đang chờ |
        | `GET /work-tasks` | Chỉ đọc, chỉ khóa loại "chỉ đọc việc nội bộ" gọi được (khóa agent bị từ chối): việc nội bộ đang mở của team cho app Manuswork |
        | `GET /keywords?heat=Hot&status=Active&since=2026-10-01T00:00:00Z&page=1` | Kho keyword + điểm (500 dòng/trang). Dùng để biết keyword nào đã có, keyword nào ăn |
        | `POST /keywords` | Đề xuất keyword (≤500/lệnh, ≤5.000/ngày) |
        | `POST /sellers` | Đề xuất shop eBay cần theo dõi (≤200/lệnh) |
        | `GET /products?status=Shortlisted&since=…` | Phản hồi của người: Shortlisted (đã chọn), Imported (đã nhập), Dismissed (bỏ qua) — học từ đây |
        | `POST /products` | Đề xuất sản phẩm (≤100/lệnh, ≤1.000/ngày) |
        | `POST /tasks/claim` | Nhận việc (giữ chỗ 20 phút) |
        | `POST /tasks/{id}/complete` | Trả kết quả |
        | `POST /tasks/{id}/fail` | Báo không làm được |
        | `POST /tasks/{id}/release` | Trả việc chưa làm về hàng, không tính lần thử (bị eBay chặn tốc độ, bị đăng xuất) |

        ### Đề xuất keyword
        ```json
        { "keywords": [ { "keyword": "insulated tumbler 40 oz", "niche": "Drinkware", "reason": "Movers & Shakers Kitchen #3, giá $18–25" } ] }
        ```
        Keyword tiếng Anh, 2–6 từ, không tên thương hiệu VeRO (Stanley, Yeti, Owala, Nike, Disney, Pokémon…). Máy chủ tự quét ZIK cho keyword mới.

        ### Đề xuất sản phẩm
        Bắt buộc có **listing eBay đối chiếu** (`ebayItemId`, chứng minh đang bán được) và **nguồn** (`asin` hoặc `supplierUrl`) và `reason`.
        ```json
        { "products": [ {
            "ebayItemId": "385184155228", "ebayTitle": "…", "ebayPrice": 16.99, "ebaySold": 273, "ebaySoldWindowDays": 90,
            "supplier": "amazon", "asin": "B0XXXXXXXX", "supplierPrice": 9.99, "supplierTitle": "…", "rating": 4.6, "reviews": 12000,
            "keyword": "insulated tumbler", "reason": "Bán 273/90 ngày trên eBay, Amazon $9.99 Prime, lãi ~$4.3",
            "evidence": { "terapeakSold90d": 38042, "amazonRank": "Movers & Shakers Kitchen #3" } } ] }
        ```
        `supplier`: amazon | walmart | aliexpress. `evidence` là JSON tự do ≤8 KB (số Terapeak, hạng Amazon…).

        ### Nhận và làm việc
        ```json
        POST /tasks/claim   { "types": ["terapeak", "amazon_match"], "limit": 10 }
        ```
        Mỗi việc: `{ "id", "type", "payload", "leaseUntil" }`. Làm xong trước `leaseUntil`, nếu không việc quay lại hàng.

        **terapeak** — payload `{ "keyword", "marketplace": "EBAY-US", "dayRange": 90 }`.
        Trong trình duyệt **đã đăng nhập eBay** (tài khoản research Minsu chỉ định), mở `https://www.ebay.com/sh/research` rồi gọi trong trang:
        ```
        POST https://www.ebay.com/sh/research/graphql   (content-type: application/json, dùng cookie phiên của trình duyệt)
        { "query": <TERAPEAK_QUERY bên dưới — giữ NGUYÊN VĂN, sửa một ký tự là eBay trả 502>, "variables": {
            "terapeakResearchInput": { "title": "<keyword>", "marketplaceId": "EBAY-US",
              "dateTimeRange": { "startDateTime": "<90 ngày trước, ISO>", "endDateTime": "<bây giờ, ISO>" },
              "checkoutStatus": ["COMPLETED"], "refundStatus": ["NO_REFUND"], "wackoTransaction": false },
            "terapeakListingInput": { "pagination": { "limit": 50, "offset": 0 } },
            "activeResearchInput": { "title": "<keyword>" },
            "activeSearchInput": { "limit": 20 },
            "includeSoldAggregates": true, "includeActiveListingCount": true, "includeActiveAggregates": false,
            "includeSoldSearchResults": true, "includeActiveSearchResults": false, "includeActiveSearch": false } }
        ```
        Trang eBay chặn gửi dữ liệu sang domain khác (CSP) → đọc kết quả trong trang, rồi gửi về ManusOps bằng script / HTTP client của bạn.
        Trả kết quả:
        ```json
        POST /tasks/{id}/complete
        { "terapeak": { "sold": 38042, "soldListings": 26439, "unsoldListings": 91773, "sellers": 16729, "averagePrice": 31.72,
          "priceChangePercent": 0.86, "averageShipping": 9.31, "freeShippingPercent": 36.86, "revenue": 1206523.08, "activeListings": 1000,
          "listings": [ { "itemId": "306986684420", "title": "…", "imageUrl": "https://i.ebayimg.com/…", "sold": 103, "price": 47.99 } ] } }
        ```
        `listings` (nên gửi): bảng listing bán chạy 90 ngày = soldSearchResults.listingMetrics.listings → itemId = listing.id · title = listing.title ·
        imageUrl = listing.image.url · sold = itemSoldCount · price = avgSoldPrice.amount. ManusOps lưu thành sản phẩm trending rồi tự tìm hàng Amazon / Walmart.
        Ánh xạ: sold = summary.itemSoldCount · soldListings = soldListingsCount · unsoldListings = unsoldListingsCount · sellers = sellerCount ·
        averagePrice = soldPrice.avgPrice.amount · priceChangePercent = soldPrice.percentage · revenue = totalRevenue.amount ·
        activeListings = activeListingsResearch.summary.uniqueListingCount (eBay chặn ở 1000).

        TERAPEAK_QUERY (chuỗi JSON — dùng nguyên giá trị, kể cả xuống dòng):
        ```json
        {{System.Text.Json.JsonSerializer.Serialize(TerapeakQuery)}}
        ```

        **amazon_match** — payload `{ "ebayItemId", "ebayUrl", "title", "price", "upc", "imageUrl", "keyword" }`.
        Tìm trên amazon.com đúng sản phẩm đó (ưu tiên UPC, rồi tên + ảnh). Trả:
        ```json
        { "amazon": { "asin": "B0XXXXXXXX", "title": "…", "price": 9.99, "imageUrl": "https://…", "rating": 4.6, "reviews": 12000, "prime": true } }
        ```
        Không tìm thấy hàng khớp: gửi `{ "amazon": { "asin": null } }` (việc xong, ghi "không tìm thấy").

        ### Báo không làm được
        ```json
        POST /tasks/{id}/fail   { "error": "eBay yêu cầu đăng nhập lại", "retryable": true }
        ```

        ## Lịch gợi ý
        - Mỗi 10 phút: `claim` → làm → `complete`, tới khi hết việc.
        - Mỗi ngày: đọc `GET /products?status=Shortlisted` + `GET /keywords?heat=Hot` để biết người đang chọn gì; quét Amazon Movers & Shakers /
          Best Sellers / New Releases + sự kiện mùa vụ; đề xuất 200–1.000 keyword mới và các sản phẩm có bằng chứng.
        - Mỗi ngày ghi một báo cáo ngắn (đọc tay) lên Google Drive cho Minsu nếu được yêu cầu — không bắt buộc.
        """;
}
