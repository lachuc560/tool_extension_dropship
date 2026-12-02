# Sản phẩm trending — Phần 2: nghiên cứu liên tục theo keyword / seller + Terapeak + AI agent

Ngày: 2026-10-11 · Người viết: AI (Opus 5.5) · Trạng thái: **Minsu duyệt 2026-10-11** ("code 1 mạch… làm bảng thống kê, rank, dữ liệu tồn tại lâu dài, seller nhìn thấy là biết nên bán sản phẩm gì, keyword nào ngay").
Nền: Phần 1 (`2026-10-10-zik-trending-design.md`, commit `119532a`) đã có kết nối ZIK trên máy chủ, bảng `TrendingItems`, trang `/dropship/trending`.

## 1. Minsu chốt (2026-10-11)
1. Grokbot / Muse chạy trên VPS ở Mỹ; cách gọi để AI tìm. Muse đã đăng nhập trong trình duyệt của AI.
2. 30 keyword/ngày là quá ít — có nhiều ngách, nhiều sản phẩm; **quét càng nhiều càng tốt**, liên tục.
3. Đề xuất của agent do **Admin hoặc seller được chỉ định** duyệt.
4. **Đọc Terapeak được** — dùng tài khoản eBay đã bị suspend nhưng vẫn research được. Xin Marketplace Insights API để sau.

## 2. Đã kiểm thực tế (2026-10-11, tài khoản thật, chỉ đọc)
### ZIK (một lệnh mỗi loại, không tốn lượt)
| Lệnh | Kết quả |
|---|---|
| `POST categoryResearch/getCategoryResearch` `{keywords, page:"1", pageSize:"100", type:"all", location:"US", condition:"New", minPrice, maxPrice, exclude, minFeedback, maxFeedback, categoryId, categoryText, subCategoryText, userId:0}` | "insulated tumbler": 73 listing; tổng `totalSales` 1.516, `successItem` 58 (listing có bán), `averagePrice` 23,87, `totalListing` 115.414. Mỗi listing: `itemId, seller, ebayTitle, ebayPrice, ebayImageUrl, numberOfSales, feedback, location, category, upc/ean/mpn, isAmzUSDropship/isWalmartDropship/isAliDropship`. **Cần cookie phiên + Bearer** (thiếu cookie → 401). |
| `GET DashboardInsight/TrendingeBayNiches?selling=ebay.com&businessModel=dropshipping&sourceProduct=amazon.com&productSource=none&nichesLocation=US` | 77 ngách `{keywords, salesEarning, isFire}` |
| `GET DashboardInsight/TrendingeBaySeller?…` (cùng tham số) | 16 seller `{sellerName, feedback, sales, isFire}` |
| `GET DashboardInsight/UpcomingEvent?globalId=US` | 23 sự kiện `{eventName, eventDate, trendingNiche[]}` (~11 keyword/sự kiện) |
| `GET Dashboard/GetEbayWeeklyBestSellers` | 10 listing bán chạy tuần `{itemId, title, sevenDaySales, currentPrice, ebayUsername}` |
| `POST CompetitiorResearch/ebay/store-search` `{competitor, dateRange:"30,14,7", …, start:0, sortColumnDirection:"des", getDetails:true}` | Shop: `activeListings, sellThrough, quantitySold, totalEarnings, averagePrice, isAmzDropshipUS…`; 50 listing/trang với `sevenDaysSales, fourteenDaysSales, thirtyDaysSales, currentPrice, uploadDate` |

`user/limits` chỉ đếm AutoPilot, TurboScanner, EbayPe (Product Explorer) → **Category Research và Competitor Research không bị đếm lượt** (gói Pro Plus). Giới hạn thực tế là nhịp gọi để không bị nghi bot.
Phiên ZIK trên trình duyệt tự đăng xuất sau 5 giờ (đúng như phần 1 đã tính: máy chủ tự đăng nhập lại).

### Terapeak (tài khoản eBay "Sabo" đang đăng nhập trong trình duyệt của AI)
- Trang Seller Hub gọi `POST https://www.ebay.com/sh/research/graphql`, truy vấn `UnifiedSearch`. **Gọi lại được chỉ bằng cookie đăng nhập**, không cần mã CSRF.
- Một lệnh trả: `itemSoldCount` (bán 90 ngày), `soldListingsCount`, `unsoldListingsCount` (→ sell-through), `sellerCount`, `avgPrice` + `% đổi so kỳ trước`, `priceRange`, `avgShipping`, `freeShippingPercent`, `totalRevenue`, số listing đang bán (`uniqueListingCount`, trần 1000), và tới 50 listing đã bán (id, tên, ảnh, số bán, giá TB, ngày bán cuối).
- Ví dụ: "insulated tumbler" 38.042 món / 16.729 seller / giá TB $31,72; "packing cubes" 27.613 món / 4.441 seller / $24,85.
- **CSP của eBay chặn script trong trang gửi sang domain khác** → không chạy được kiểu "dán script vào tab eBay rồi đẩy về app". Phải là: extension Chrome (service worker không bị CSP trang) hoặc agent có trình duyệt riêng (Muse/Grokbot: tra trong tab, gửi kết quả bằng script trên máy của nó).

### Muse
- Muse là AI agent có máy ảo riêng (thư mục `~/workspace`, cron, Python, render video), trình duyệt IP Mỹ (Ashburn, VA) đọc được Amazon.com, tải file lên Google Drive (cần Minsu duyệt thẻ quyền), có lịch tự chạy.
- Đoạn chat "Quét Amazon dropship hằng ngày sang eBay" (2026-10-10): Muse đã đề xuất 10 ngách + ~40 keyword, nguồn Movers & Shakers / Best Sellers, checklist chọn hàng, và hỏi Minsu chọn mô hình vận hành. Muse cũng cảnh báo chính sách eBay về mua hàng từ nhà bán lẻ khác giao thẳng cho khách — **việc đó Minsu quyết, app không đổi hành vi**.

## 3. Kiến trúc
```
            ┌──────────── Máy chủ ManusOps (24/7) ─────────────┐
 ZIK API ◄──┤ ResearchTick mỗi phút: keyword / seller đến hạn   │
            │ → KeywordRun / SellerRun → TrendingItems + điểm   │
            │ Hàng việc AgentTasks: terapeak, amazon_match      │
            └──────▲───────────────────────▲───────────────────┘
                   │ X-Api-Key (agent)     │ X-Api-Key (extension)
     Muse / Grokbot (VPS Mỹ, 24/7)     Extension Chrome (khi Chrome mở,
     - nhận việc Terapeak/Amazon        đăng nhập eBay "Sabo")
     - đề xuất keyword, sản phẩm        - nhận việc Terapeak
```
**Google Drive không làm đường truyền dữ liệu**: agent gọi thẳng API của app bằng khóa riêng (nhanh, có kiểm tra, có nhật ký; không cần dựng Google Cloud + quyền thư mục). Muse vẫn có thể lưu báo cáo đọc tay lên Drive cho Minsu nếu muốn — app không phụ thuộc.

## 4. Phần 2A — Bộ máy nghiên cứu trên máy chủ (không cần agent)
### 4.1 Kho keyword `ResearchKeywords`
`Keyword` (chuẩn hóa thường, ≤120, duy nhất), `Source` (Catalog / ZikNiche / ZikEvent / ZikBestSeller / Expansion / Seller / Manual / Agent), `SourceDetail` (tên sự kiện, seller, tên agent…), `Status` (Active / Paused / Rejected / Proposed), `Priority`, `NextRunAt`, `LastRunAt`, `RunCount`, số liệu ZIK lần cuối (bán, listing có bán / listing trả về, giá TB, số listing Amazon-dropship), số liệu Terapeak lần cuối (bán 90 ngày, sell-through, seller, giá TB, % đổi giá, doanh thu, listing đang bán, `TerapeakAt`), `Score`, `Heat` (Hot/Warm/Cold), `Reason`, người/agent tạo.
Nguồn nạp tự động:
- **Catalog** (đêm): cụm 2–4 từ lặp ≥2 lần trong tên sản phẩm của kho + nguồn đã nhập (bỏ stop-word).
- **ZIK** (mỗi lượt đồng bộ 6 giờ của phần 1): 77 ngách, keyword của sự kiện trong 60 ngày tới (ưu tiên cao), tên rút gọn của 10 listing bán chạy tuần.
- **Mở rộng (Expansion)**: sau mỗi lượt keyword Hot, lấy cụm 2–4 từ xuất hiện trong ≥3/20 tên listing bán chạy nhất → keyword mới (tối đa 500/ngày). Kho tự lớn lên không cần AI.
- **Thủ công**: dán nhiều dòng một lần trên trang.
- **Agent**: qua API (§5) — mặc định vào thẳng hàng quét (quét chỉ là đọc dữ liệu); có công tắc "Keyword của agent cũng phải duyệt".

### 4.2 Lượt quét liên tục
Job Hangfire `trending-research-tick` mỗi phút (không chạy chồng): lấy keyword/seller đến hạn theo `Priority` rồi `NextRunAt`, gọi ZIK cách nhau **20 giây** (≈3 lệnh/phút), **trần 3.000 lệnh/ngày** (chỉnh được 5–120 giây, 100–10.000/ngày). Lỗi ZIK (429/5xx/dữ liệu lạ) → tạm dừng nghiên cứu 30 phút; lỗi đăng nhập theo luồng phần 1. Chu kỳ quét lại: Hot 2 ngày, Warm 7 ngày, Cold 21 ngày; mỗi đêm bốc ngẫu nhiên 50 keyword Cold quét lại sớm.
Mỗi keyword: `categoryResearch` → `ResearchRun` (lịch sử, **giữ vĩnh viễn**) + cập nhật số liệu trên keyword + lưu tối đa 10 listing có bán ≥ 10 và giá $10–150 vào `TrendingItems` (`Origin = ZikKeyword`, nhà cung cấp `Unknown` cho tới khi tìm được nguồn).
Seller theo dõi `ResearchSellers`: 16 seller nóng của ZIK, seller nổi trong listing của keyword Hot, thêm tay, agent đề xuất → `store-search` mỗi 3 ngày (Hot) / 10 ngày → listing bán ≥ 10 trong 30 ngày vào `TrendingItems` (`Origin = ZikSeller`).
**Dữ liệu giữ lâu dài** (Minsu yêu cầu): không xóa sản phẩm, keyword, seller hay lịch sử lượt quét. Dòng lâu không thấy lại chỉ tụt khỏi bảng xếp hạng (xếp hạng chỉ tính dòng thấy trong 30 ngày), vẫn tìm lại được.

### 4.3 Điểm "winning" 0–100
Keyword (ưu tiên số Terapeak ≤30 ngày tuổi, không có thì ước từ ZIK, ghi rõ nguồn):
- Nhu cầu 40đ: bán 90 ngày theo thang log (100 → 0, 1.000 → 16, 10.000 → 32, ≥30.000 → 40).
- Sell-through 25đ: đủ điểm ở ≥60%.
- Tốc độ mỗi seller 20đ: bán / seller, đủ điểm ở ≥5 món/seller/90 ngày.
- Giá hợp 15đ: giá TB $15–60 đủ điểm, giảm dần tới $5 và $150.
Hot ≥70, Warm 40–69, Cold <40. Sản phẩm: bán của listing 45đ + điểm keyword gốc 20đ + ROI 20đ (nếu biết giá nguồn; không biết thì chia lại) + giá hợp 15đ. Trọng số nằm một chỗ trong code, đổi được sau khi xem số thật.

### 4.4 Giao diện
Tab đầu **Nên bán ngay** (mặc định, mọi nhân viên thấy): chỉ số tổng (keyword trong kho, quét hôm nay, keyword nóng, sản phẩm mới tuần này, việc Terapeak, đề xuất chờ duyệt); **Top keyword nên list** (xếp theo điểm, có số bán, sell-through, giá TB, seller, mũi tên tăng/giảm so lượt trước); **Top sản phẩm nên bán** (điểm, lý do ngắn: bán nhiều / ROI / đang lên); **Đang lên** (keyword + sản phẩm tăng ≥30% so lượt trước); **Sự kiện sắp tới** kèm keyword; **Seller đáng học**; biểu đồ lượt quét + keyword nóng 30 ngày. Các tab còn lại: **Sản phẩm** (thêm cột Điểm, lọc theo nguồn Trending / Autopilot / Keyword / Seller / Agent, lọc theo keyword; dòng chưa có nguồn hiện "Tìm trên Amazon" + "Nhờ agent tìm nguồn") · **Keyword** (bảng kho: keyword, nguồn, bán ZIK, bán 90 ngày Terapeak, sell-through, seller, giá TB, điểm, lần quét cuối; Quét ngay / Tạm dừng / Bỏ; ô dán nhiều keyword) · **Seller** · **Agent** (khóa agent, hoạt động hôm nay, hàng việc). Cài đặt nghiên cứu (nhịp, trần/ngày, ngưỡng lưu sản phẩm) trong ngăn kéo Cài đặt hiện có.

## 5. Phần 2B — API cho AI agent + duyệt đề xuất
### 5.1 Khóa agent
`UserApiKeys` thêm `Kind` (Extension / Agent). Admin tạo khóa agent ở tab Agent (đặt tên "Muse", "Grokbot"); khóa hiện một lần, **Minsu tự dán vào Muse/Grokbot** (AI không chép khóa vào chat). Khóa agent **không** gọi được endpoint của extension (nhập sản phẩm) và ngược lại chỉ được việc Terapeak.

### 5.2 Endpoint (`/api/agent`, header `X-Api-Key`)
| Endpoint | Việc |
|---|---|
| `GET guide` (không cần khóa) | Hướng dẫn markdown cho agent: luật, schema, công thức Terapeak GraphQL, nhịp gọi |
| `GET me` | Tên khóa, hạn mức, đếm hôm nay |
| `GET keywords?status=&heat=&since=&page=` | Đọc kho + điểm (để AI học keyword nào ăn) |
| `POST keywords` | Đề xuất ≤500/lệnh, ≤5.000/ngày/khóa, kèm ngách + lý do |
| `GET products?status=&since=` | Phản hồi của người: dòng đã Chọn / Nhập / Bỏ qua |
| `POST products` | Đề xuất sản phẩm ≤100/lệnh, ≤1.000/ngày: ASIN hoặc URL Walmart/AliExpress, giá nguồn, listing eBay đối chiếu, keyword, lý do, bằng chứng (số Terapeak…) |
| `POST tasks/claim` `{types, limit≤50}` | Nhận việc, giữ chỗ 20 phút |
| `POST tasks/{id}/complete` · `tasks/{id}/fail` | Trả kết quả / báo lỗi (có cờ thử lại) |

Loại việc: `terapeak` (keyword → kết quả UnifiedSearch rút gọn), `amazon_match` (tên/UPC/ảnh listing eBay → ASIN, giá, rating, số review, Prime). Máy chủ tự tạo việc Terapeak cho keyword Hot/Warm chưa có số ≤14 ngày và việc Amazon cho sản phẩm điểm ≥70 chưa có nguồn; người bấm "Nhờ agent tìm nguồn" cũng tạo việc. Việc quá hạn giữ chỗ quay lại hàng; 3 lần lỗi thì dừng.

### 5.3 Duyệt
- Sản phẩm agent đề xuất vào trạng thái mới **`Proposed`** (chip "Agent đề xuất"), hiện lý do + bằng chứng. Chỉ **người duyệt** bấm Duyệt (→ Mới, mọi người thấy) hoặc Từ chối (→ Bỏ qua). Nhân viên thường không Chọn được dòng chưa duyệt.
- **Người duyệt** = Quản trị hệ thống, Quản trị team, hoặc nhân viên được bật "Duyệt đề xuất AI agent" ở trang Người dùng (cột mới `Users.CanReviewAgentProposals`).
- Kết quả Terapeak / Amazon do agent trả là **dữ liệu tra cứu**, ghi thẳng (có nhãn "agent tra"), không cần duyệt. Agent không bao giờ được Chọn / Nhập / đăng eBay.
- Mọi lệnh của agent vào nhật ký audit (`agent.keywords`, `agent.products`, `agent.task`).

## 6. Phần 2C — Extension tra Terapeak (đường dự phòng chạy bằng code của mình)
Popup extension thêm công tắc "Tự tra Terapeak bằng tài khoản eBay đang đăng nhập". Bật lên: mỗi phút service worker nhận ≤3 việc `terapeak`, gọi GraphQL (mỗi lệnh cách 10 giây), gửi kết quả; eBay trả chưa đăng nhập → tự tắt và báo trên biểu tượng. Thêm quyền `alarms`; bản 0.10.0 phải nạp lại tay trong Chrome.

## 7. Phần 2D — Nối Muse / Grokbot (sau khi deploy)
1. Admin tạo khóa agent "Muse" → Minsu dán khóa vào Muse (biến môi trường trên máy ảo của Muse).
2. Minsu đăng nhập eBay "Sabo" trong trình duyệt của Muse (để tra Terapeak 24/7).
3. AI (Minsu cho phép) nhắn Muse: đọc `https://manusops.com/api/agent/guide`, dựng 2 lịch: (a) mỗi 10 phút nhận việc Terapeak + Amazon; (b) mỗi ngày đề xuất keyword từ Movers & Shakers / Best Sellers / New Releases / mùa vụ và đề xuất sản phẩm có bằng chứng.
4. Grokbot làm y như vậy với khóa riêng.

## 8. Rủi ro
- ZIK có thể chặn nếu gọi dồn: giữ nhịp 20 giây, trần ngày, tạm dừng khi lỗi; Minsu chịu rủi ro tài khoản (đã chốt ở phần 1).
- Terapeak bằng tài khoản Sabo: eBay có thể giới hạn hoặc đăng xuất phiên; agent / extension báo lỗi, việc quay lại hàng. Không vượt captcha.
- Điểm chỉ là ước lượng; người vẫn kiểm qua link eBay đã bán / Terapeak trước khi Chọn.
- Bảng `TrendingItems` và `ResearchRuns` lớn dần (ước ~1 triệu dòng lịch sử/năm ở trần 3.000 lệnh/ngày) — Postgres chịu được; chỉ mục theo (Status, Score), (Origin, LastSeenAt), (KeywordId, RanAt).

## 9. Ngoài phạm vi
Tự đăng eBay; đơn xin Marketplace Insights (để sau); ZIK `FindItemOnAmazon` (chưa rõ tham số — dùng agent `amazon_match` trước); Walmart / AliExpress giao diện riêng (phần 3).

## 10. Thứ tự làm
2A (bộ máy + tab Keyword/Seller + điểm) → 2B (API agent + duyệt + tab Agent) → 2C (extension) → deploy khi Minsu nói "deploy" → 2D (nối Muse/Grokbot).

## 11. Điều chỉnh khi code (2026-10-11)
- Thống kê theo ngày đếm thẳng từ `ResearchRuns.Day` (không dùng bộ đếm cộng dồn — lệch khi job quét, agent và đồng bộ chạy song song); `ResearchDailyStats`
  chỉ chụp số keyword nóng / đang quét mỗi lượt.
- Ưu tiên hàng quét: thêm tay 8 · sự kiện ≤30 ngày 7 · ngách đang nóng 6 · quét lại keyword **nóng 3** · agent 2 · ấm 1 · còn lại 0 — để keyword agent đổ về
  hàng nghìn không chen mất lượt quét lại của keyword nóng.
- Keyword của seller nóng (`Source = Seller`): 5 tên listing bán chạy nhất → keyword ngắn, tối đa 300/ngày.
- Extension không gửi thẳng từ trang eBay (CSP): service worker chạy GraphQL **trong** tab eBay bằng `chrome.scripting.executeScript` (world MAIN) rồi tự gửi về.
- Điểm keyword chỉ có ZIK: nhu cầu theo tổng bán của tối đa 100 listing, "sell-through" = tỉ lệ listing có bán, cạnh tranh theo tổng listing đang bán
  (≤2.000 dễ, ≥200.000 bão hòa). Có Terapeak ≤30 ngày thì dùng số Terapeak.

### Tin nhắn mẫu gửi Muse (sau deploy, khi Minsu cho phép; khóa do Minsu tự dán, không nằm trong tin)
> Chào Muse, đây là AI (trợ lý code của anh Minsu). Từ nay em giúp trang "Sản phẩm trending" của ManusOps. Hướng dẫn đầy đủ ở
> https://manusops.com/api/agent/guide — đọc kỹ phần luật. Khóa API anh Minsu đã đưa em (biến `MANUSOPS_AGENT_KEY`), gửi trong header `X-Api-Key`.
> Việc cần dựng: (1) cron mỗi 10 phút: `POST /api/agent/tasks/claim {"types":["terapeak","amazon_match"],"limit":10}` → tra Terapeak trong trình duyệt
> đã đăng nhập eBay research (gọi GraphQL trong trang Seller Hub như hướng dẫn) / tìm ASIN trên amazon.com → `complete` hoặc `fail`; giữ nhịp ≥10 giây/lệnh
> Terapeak, gặp captcha hay bị đăng xuất thì báo lỗi và dừng, không vượt. (2) Mỗi ngày: đọc `GET /api/agent/products?status=Shortlisted` và
> `GET /api/agent/keywords?heat=Hot` để biết người đang chọn gì; quét Amazon Movers & Shakers / Best Sellers / New Releases + mùa vụ US; đề xuất 200–1.000
> keyword (`POST /api/agent/keywords`) và sản phẩm có listing eBay đối chiếu + nguồn + lý do + bằng chứng (`POST /api/agent/products`). Em chỉ đề xuất —
> người duyệt mới chọn / nhập. Làm xong lịch thì báo lại anh Minsu một dòng.

