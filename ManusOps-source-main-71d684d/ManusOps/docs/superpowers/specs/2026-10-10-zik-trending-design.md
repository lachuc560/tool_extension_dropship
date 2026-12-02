# Sản phẩm trending từ ZIK — Phần 1: kết nối ZIK + trang Amazon

Ngày: 2026-10-10 · Người chốt: Minsu · Người viết: AI (Opus 5.5)
Trạng thái: Minsu duyệt 2026-10-10; đã code ở nhánh `ai/trending-zik` (ghép `main`, chưa deploy).

**Điều chỉnh khi code (thực nghiệm 2026-10-10):** (1) `auth/refresh` trả lại đúng token đang có, không gia hạn → token hết hạn thì đăng nhập lại;
giãn giữa hai lần đăng nhập **1 giờ** (không phải 6 giờ như §2.1/§6 — 6 giờ sẽ chặn mọi lượt đồng bộ vì token chỉ sống 5 giờ). (2) Bộ lọc tự quét
mặc định là **bộ nới** `bán ≥ 10/30 ngày, giá $15–200, cạnh tranh ≥ 3, 100 SP` (bộ gốc ZIK ở §1 chỉ ra 2 SP/lượt); đổi được trong Cài đặt quét. (3) Sau review: tự quét **chờ 24 giờ sau lần đăng nhập ZIK đầu tiên** (§7: để kiểm phiên trình duyệt trước khi tốn lượt);
khoảng an toàn token 10 phút; gặp 401 thì đăng nhập lại thẳng (refresh chỉ trả lại token vừa bị từ chối).

## 0. Bối cảnh và quyết định đã chốt

- Minsu muốn trang **nguồn sản phẩm trending** trong app, làm **Amazon.com trước**, sau đó Walmart / AliExpress.
- Nguồn dữ liệu: **ZIK Analytics, tài khoản trả phí của Minsu** (gói Pro Plus năm `StandardY`, hạn 2027-01-02).
  ZIK không có API công khai; repo duy nhất trên GitHub (`aqilix/zikanalytics`, PHP 2020) đọc HTML trang cũ, không còn chạy.
  ZIK hiện tại là SPA `app.zikanalytics.com` gọi API JSON `https://api.zikanalytics.com/` — app sẽ gọi API này.
- **Rủi ro điều khoản ZIK (có thể bị khóa tài khoản): Minsu chấp nhận và chịu trách nhiệm** (2026-10-10).
- **Máy chủ tự kéo** (không qua extension) — Minsu chọn.
- **Máy chủ tự quét theo lịch** (tốn lượt Autopilot trong gói) — Minsu chọn; luôn chừa lượt cho người.
- PicClick / WatchCount: `robots.txt` chặn bot → **không quét**; chỉ gắn link mở sẵn từ khóa cho người xem tay.
- `AGENTS.md` dòng "Research/spy… để `../Dropship-Grok`" sửa thành: báo cáo research/spy vẫn ở Dropship-Grok; **tính năng
  trending/ZIK nằm trong app** (Minsu chốt 2026-10-10).

### Chia phần (mỗi phần một spec + kế hoạch riêng)
1. **Phần 1 (spec này):** kết nối ZIK trên máy chủ, đồng bộ Trending + Autopilot, tự quét theo lịch, trang "Sản phẩm trending".
2. **Phần 2:** nghiên cứu hằng ngày theo **keyword có sẵn / ngẫu nhiên**, **seller**, **ngách**, sản phẩm bán chạy; AI agent
   (Grokbot / Muse chạy 24/7) đề xuất keyword + sản phẩm mới qua API, tự tra eBay (Browse API) để đánh giá lại; **người duyệt mới vào kho**.
   Công cụ ZIK đã thấy cho phần này: `productResearch/getProductResearch`, `competitiorResearch/loadCompetitors`,
   `categoryResearch/getCategoryResearch`, `DashboardInsight/TrendingeBayNiches`, `TrendingeBaySeller`, tab "500 Best Selling Items on eBay".
3. **Phần 3:** Walmart / AliExpress — cùng kết nối, chỉ khác mã nhà cung cấp. Phần 1 đã **lưu sẵn** mọi nhà cung cấp ZIK trả về.

## 1. Hợp đồng API ZIK đã kiểm (2026-10-10, đọc trên tài khoản Minsu)

Chung: base `https://api.zikanalytics.com/`, header `authorization: Bearer <accessToken>`, `Origin: https://app.zikanalytics.com`,
cookie gửi kèm (`credentials: include`). Phản hồi dạng `{ "result": …, "success": true }`.

| Việc | Lệnh | Ghi chú |
|---|---|---|
| Đăng nhập | `POST auth/login` body `{ email, password, sessionID: null, zuda: false }` | Không captcha. Trả `result.accessToken` (JWT sống **5 giờ**), refresh nằm ở cookie httpOnly |
| Gia hạn | `GET auth/refresh` (chỉ cookie) | Trả token mới — dạng phản hồi kiểm lại khi code (fixture) |
| Hạn mức | `GET user/limits?tool=AutoPilot` (`TurboScanner`, `EbayPe`) | `{ scansLeft, limitReached, limit }` — hôm nay Autopilot 10, Turbo 10, EbayPe 100 |
| Trending Amazon | `GET DashboardInsight/TrendingProducts?selling=ebay.com&businessModel=dropshipping&sourceProduct=amazon.com&productSource=none` | Không tốn lượt. ~22 dòng: `asin, itemId, title, price, profit, sales, totalSold, seller, image, isFire, currencySymbol` |
| Danh sách lượt Autopilot | `GET AutoPilot/LoadScans` | `autoScanId, name, supplier, itemFound, status, dateCreated, dateRange, priceFrom/To, salesFrom, compitionfrom, numberofproduct…` |
| Kết quả một lượt | `POST AutoPilot/loadScan` body `{ autoScanId, start, length: 50, sortColumn: "Sales", sortColumnDir: "desc" }` | `result.{ scanResult[], recordsTotal, recordsFiltered }` |
| Bắt đầu quét | `POST AutoPilot/StartScan` (body dưới) | Trả `{ message: "OK" }`; **tốn 1 lượt**; kết quả về dần (lượt mẫu 194845 ra 2 dòng) |

Dòng kết quả Autopilot (lượt mẫu Amazon, 2026-10-10):
`asin, supplier ("US"), supplierLink, suppliertitle, supplierPrice, supplierImage, ebayId, ebayLink, ebayTitle, ebayPrice, ebayImage,
sales (trong dateRange ngày), compition, profit, roi (%), sellthrough (%), sucessRate (%), autoScanId, autoScanDetailId, isDeleted`.

Mã nhà cung cấp: `US` Amazon.com · `UK` Amazon UK · `WAL` Walmart · `Ali` AliExpress.

Body `StartScan` bộ mẫu **"High revenue Amazon.com Products"** (chụp đúng lệnh trang ZIK gửi):
```json
{"name":"High revenue Amazon.com Products","supplier":"US","saleRange":30,"categories":null,"priceFrom":30,"priceTo":500,
 "salesfrom":30,"sellThroughfrom":0,"sellThrough":null,"sucessRatefrom":0,"sucessRate":null,"minTotalReviews":0,"maxTotalReviews":0,
 "competitionfrom":5,"roifrom":0,"roi":null,"rating":null,"minBsr":0,"maxBsr":0,"numberOfProducts":100,"onlyPrime":0,
 "similar":false,"profitfrom":0,"profit":null,"chunk":0,"categoriesRequest":null}
```
Turbo Scanner (`TurboScanner/GetTurboScanHistory`, `LoadTurboScanResults`) **chưa có mẫu dòng kết quả** → ngoài phần 1.

## 2. Kiến trúc

```
Hangfire ──► ZikSyncJob (6 giờ) ─┐                        ┌─► TrendingItems
          └► ZikAutoScanJob (ngày)┼─► ZikService ─► ZikClient ─► api.zikanalytics.com
TrendingController ──────────────┘        │
SourceProductService.Import ──► TrendingImportLinker (ASIN khớp → Đã nhập)
```

### 2.1 `Integrations/Zik/` — `IZikClient` / `ZikClient`
- Một việc: nói chuyện với ZIK. Không biết gì về DB ngoài kho phiên `IZikSessionStore`.
- `HttpClient` riêng (typed client), `CookieContainer` cho `api.zikanalytics.com`, header giống app ZIK (Origin, Referer, UA trình duyệt).
- **Nhịp:** tối thiểu 2 giây giữa hai lệnh (semaphore + delay); timeout 60 giây.
- **Phiên:** trước mỗi lệnh, token còn < 10 phút → `auth/refresh`; lệnh trả 401 → refresh một lần rồi gọi lại; refresh hỏng → đăng nhập
  lại **nếu lần đăng nhập trước cách ≥ 6 giờ** (lần đầu thì đăng nhập ngay); không thì báo lỗi `ZikSessionExpired`.
  Sai mật khẩu → lỗi `ZikLoginFailed`, ngừng thử tới khi đổi `.env` hoặc người bấm "Thử kết nối lại".
- **Đọc chịu lỗi:** parse bằng `JsonElement`; thiếu trường bắt buộc (`ebayId`) → bỏ dòng, đếm `SkippedRows`; đổi tên trường không làm sập lượt.
- Hàm: `GetLimitsAsync(tool)`, `GetTrendingProductsAsync(sourceProduct)`, `GetAutopilotScansAsync()`, `GetAutopilotScanPageAsync(id, start)`,
  `StartAutopilotScanAsync(ZikAutopilotFilters)`.
- Cấu hình: biến môi trường `ZIK_EMAIL`, `ZIK_PASSWORD` (Minsu tự điền vào `.env` trên VPS; `.env` đã nạp vào container qua `env_file`).
  Thiếu một trong hai → tính năng ở trạng thái "Chưa kết nối", job bỏ qua, không lỗi.
- **Bí mật:** token + cookie lưu DB bằng `ITokenProtector` có sẵn (khóa `keys/token-encryption.key`); không log token, cookie, mật khẩu, body đăng nhập.

### 2.2 `Features/Trending/`
- `ZikService`: đồng bộ, tự quét, đọc trạng thái; dùng `IZikClient` + `AppDbContext`.
- `ZikSyncJob` (Hangfire `trending-zik-sync`, cron `15 */6 * * *`, `DisableConcurrentExecution`):
  1. `user/limits?tool=AutoPilot` → lưu `ScansLeft`.
  2. Trending Amazon → upsert (`Origin = ZikTrending`).
  3. `AutoPilot/LoadScans` → upsert `ZikScans`; với lượt chưa kéo đủ (`ItemsPulled < ItemFound`) **hoặc** tạo < 48 giờ (còn đang chạy)
     → `loadScan` theo trang 50 tới `recordsTotal` → upsert (`Origin = ZikAutopilot`, `OriginRef = autoScanId`). Lượt đã đủ và cũ thì bỏ qua.
  4. Ghi `LastSyncAt`, `LastSyncError`, số dòng mới / cập nhật / bỏ qua.
- `ZikAutoScanJob` (Hangfire `trending-zik-autoscan`, cron `30 2 * * *`):
  chạy khi `AutoScanEnabled` **và** `now − LastAutoScanAt ≥ AutoScanEveryDays` **và** `scansLeft > AutoScanReserve` **và** không `limitReached`
  → `StartScan` với bộ lọc đã lưu, tên `"ManusOps · <tên mẫu> · dd/MM"` → ghi `ZikScans` (`StartedByApp = true`) → xếp `ZikSyncJob` chạy sau 2 giờ.
- `TrendingImportLinker`: gọi trong luồng nhập `SourceProductService` sau khi lưu; `Source = Amazon` và `SourceProductId` (ASIN, extension đã
  chuẩn hóa) khớp `TrendingItem.SupplierItemId` (nhà cung cấp Amazon) → `Status = Imported`, gắn `SourceProductId`. Lỗi linker không làm hỏng nhập.

## 3. Dữ liệu (một migration `AddZikTrending`)

**`ZikConnections`** (một dòng): `Id`, `EncryptedAccessToken?`, `AccessTokenExpiresAt?`, `EncryptedCookies?`, `LastLoginAt?`, `LastLoginError?`,
`LastSyncAt?`, `LastSyncError?`, `LastSyncStatsJson?`, `AutopilotScansLeft?`, `AutopilotScanLimit?`, `LimitsCheckedAt?`,
`AutoScanEnabled` (mặc định **true**), `AutoScanEveryDays` (**3**), `AutoScanReserve` (**3**), `AutoScanFiltersJson` (bộ mẫu ở §1),
`LastAutoScanAt?`, `UpdatedAt`.

**`ZikScans`**: `Id`, `ZikScanId` (unique), `Tool` (`Autopilot`), `Name`, `Supplier`, `ItemFound`, `ItemsPulled`, `ZikCreatedAt`,
`PulledAt?`, `StartedByApp`, `FiltersJson?`.

**`TrendingItems`**:
- Khóa: `Id`; **unique (`Supplier`, `EbayItemId`)** — cùng listing eBay thấy lại thì cập nhật số liệu, `LastSeenAt`, `TimesSeen++`.
- Nhà cung cấp: `Supplier` (`AmazonUS` / `AmazonUK` / `Walmart` / `AliExpress` / `Unknown`), `SupplierItemId` (ASIN…, index), `SupplierUrl?`,
  `SupplierTitle?`, `SupplierPrice?`, `SupplierImageUrl?`.
- eBay: `EbayItemId`, `EbayUrl`, `EbayTitle`, `EbayPrice?`, `EbayImageUrl?`, `EbaySeller?`.
- Chỉ số ZIK: `Sales?`, `SalesWindowDays?`, `TotalSold?`, `Competition?`, `Profit?`, `RoiPercent?`, `SellThroughPercent?`, `SuccessRatePercent?`, `IsFire`.
- Nguồn: `Origin` (`ZikTrending` / `ZikAutopilot`), `OriginRef?` (autoScanId), `FirstSeenAt`, `LastSeenAt`, `TimesSeen`.
- Xử lý: `Status` (`New` / `Shortlisted` / `Dismissed` / `Imported`), `StatusChangedByUserId?`, `StatusChangedAt?`, `SourceProductId?`.
- Phạm vi: **dùng chung toàn hệ thống** (một tài khoản ZIK cho cả công ty); trạng thái cũng chung. Lọc theo team để phần sau nếu cần.
- Số liệu đổi theo lần thấy cuối (không lưu lịch sử từng lần — phần 2 nếu cần xu hướng).

## 4. API (`TrendingController`, `/api/trending`)

| Lệnh | Quyền | Việc |
|---|---|---|
| `GET /api/trending` | SystemAdmin, TeamAdmin, Employee | Lọc `supplier, status, origin, search, minSales, minProfit, minRoi, minPrice, maxPrice`; sắp `lastSeen` (mặc định) / `sales` / `profit` / `roi` / `sellThrough`; phân trang; kèm đếm theo trạng thái |
| `PATCH /api/trending/{id}` | như trên | `{ status }` (không cho tự đặt `Imported`) — ghi audit `trending.status` |
| `POST /api/trending/status` | như trên | đổi trạng thái hàng loạt `{ ids[], status }` (≤ 200) |
| `GET /api/trending/zik` | như trên | đã cấu hình chưa, kết nối OK chưa, `LastSyncAt`/lỗi, lượt còn, cài đặt tự quét, 5 lượt quét gần nhất |
| `POST /api/trending/zik/sync` | SystemAdmin, TeamAdmin | xếp `ZikSyncJob` ngay (từ chối nếu lần trước < 2 phút) |
| `POST /api/trending/zik/scan` | SystemAdmin, TeamAdmin | quét ngay bằng bộ lọc đã lưu; được dùng tới lượt cuối (người bấm) — giao diện bắt xác nhận, ghi audit `trending.scan` |
| `PUT /api/trending/zik/settings` | SystemAdmin | `AutoScanEnabled`, `AutoScanEveryDays` (1–30), `AutoScanReserve` (0–10), bộ lọc (giá, bán tối thiểu, cạnh tranh, số ngày 7/14/30, số SP) |
| `POST /api/trending/zik/reconnect` | SystemAdmin | xóa trạng thái `ZikLoginFailed`, thử đăng nhập lại ngay |

Kế toán (Accountant) không thấy trang.

## 5. Giao diện — trang "Sản phẩm trending"

- Đường dẫn `/dropship/trending`; menu nhóm **Kinh doanh**, ngay dưới "Nguồn sản phẩm". Chỉ kênh Dropship. Theo nền Aven + `od-craft`.
- **Thanh ZIK** đầu trang (một dòng): "ZIK · đã kết nối · đồng bộ 14:15" · "Autopilot còn 9/10 lượt" · "Tự quét: 3 ngày/lượt, chừa 3" ·
  nút **Đồng bộ ngay** · **Quét mới** (hộp xác nhận ghi rõ sẽ dùng 1 lượt, còn lại bao nhiêu) · biểu tượng cài đặt (SystemAdmin, mở ngăn kéo).
- Thẻ trạng thái kiểu chips có số: **Mới · Đã chọn · Đã nhập · Bỏ qua**. Phạm vi nhà cung cấp kiểu scope — chỉ hiện nhà cung cấp có dữ liệu (phần 1: Amazon.com).
- Bộ lọc: tìm theo tên/ASIN, giá Amazon từ–đến, bán tối thiểu, lãi tối thiểu, nguồn (Trending / Autopilot).
- **Bảng** (vừa 1440 không cuộn ngang; mỗi thông tin một lần):
  - **Sản phẩm**: ảnh, tên (ưu tiên tên Amazon, không có thì tên eBay), dòng phụ `ASIN · người bán eBay`.
  - **Giá**: `$29.97 → $39.99` (Amazon → eBay).
  - **Lãi**: `$4.12` đậm, dòng phụ `ROI 14%`.
  - **Bán**: `42 / 30 ngày`, dòng phụ `sell-through 600%`; cạnh tranh ở tooltip.
  - **Nguồn**: "Trending" hoặc "Autopilot · tên lượt", dòng phụ "thấy 10/10".
  - **Thao tác**: Chọn / Bỏ qua; nút chính **Mở Amazon để nhập** (mở `SupplierUrl` tab mới — extension crawl như hiện nay, ASIN khớp thì dòng tự
    sang Đã nhập); menu: Xem listing eBay · PicClick · WatchCount (link mở sẵn từ khóa = 6 từ đầu tên eBay; định dạng link WatchCount kiểm khi code).
  - Chọn nhiều dòng → thanh hàng loạt: Chọn / Bỏ qua.
- **5 trạng thái:** đang tải (khung xương bảng) · rỗng theo thẻ (ví dụ "Chưa có sản phẩm mới — lượt quét kế tiếp …") · **chưa cấu hình ZIK**
  (hướng dẫn điền `ZIK_EMAIL`/`ZIK_PASSWORD` vào `.env` trên VPS, không hiện giá trị) · lỗi kết nối (thông báo + "Thử kết nối lại" cho SystemAdmin) ·
  biên: thiếu giá Amazon (dòng Trending) → ô Giá chỉ hiện giá eBay, thiếu lãi → để trống.

## 6. Lỗi và an toàn
- Mọi lỗi ZIK → ghi `LastSyncError` (thông điệp ngắn, không chứa token) + log cảnh báo; trang hiện lỗi; job không ném lại để Hangfire khỏi thử dồn.
- Hai lần đăng nhập cách nhau ≥ 6 giờ để không giành phiên với Minsu trên trình duyệt. **Kiểm sau deploy:** máy chủ đăng nhập xong, phiên ZIK
  trên trình duyệt của Minsu còn dùng được không. Nếu ZIK chỉ cho một phiên → dừng tự đăng nhập, báo Minsu chọn cách khác.
- Không gọi lệnh xóa của ZIK (DeleteScan…), không gọi lệnh tải lên eBay của ZIK (`UploadProducts`).
- eBay không bị đụng tới trong phần này (chỉ đọc dữ liệu ZIK). Nút Submit/Publish vẫn do người bấm như cũ.

## 7. Kiểm thử
- **BE (xUnit, theo bộ test hiện có):**
  - `ZikClient` với `HttpMessageHandler` giả + fixture JSON đã làm sạch (`tests/.../Fixtures/Zik/*.json`, không userId thật, không token):
    đăng nhập lưu token mã hóa; token sắp hết → refresh; 401 → refresh → gọi lại; refresh hỏng + lần đăng nhập < 6 giờ → `ZikSessionExpired`;
    dòng thiếu `ebayId` bị bỏ và đếm.
  - `ZikSyncJob`: upsert không trùng (`Supplier`, `EbayItemId`), `TimesSeen`/`LastSeenAt`, phân trang `loadScan`, lượt < 48 giờ được kéo lại,
    lượt đủ và cũ bị bỏ qua, chưa cấu hình → không gọi gì.
  - `ZikAutoScanJob`: chỉ quét khi đủ cả bốn điều kiện; tên lượt; ghi `ZikScans`.
  - `TrendingImportLinker`: nhập Amazon ASIN trùng → Đã nhập + gắn; ASIN không trùng / nguồn khác → không đổi; linker lỗi → nhập vẫn thành công.
  - Controller: lọc, sắp, phân trang, quyền (Accountant 403; Employee không quét / không sửa cài đặt), không cho PATCH `Imported`.
- **FE (Vitest):** các trạng thái trang (tải, rỗng, chưa cấu hình, lỗi, có dữ liệu), đổi trạng thái một dòng + hàng loạt, hộp xác nhận Quét mới.
- Chạy đủ: lint, `tsc -b`, test FE, build, `dotnet test`.
- **Sau deploy:** Minsu điền `.env` → khởi động lại API → "Đồng bộ ngay" → so số dòng với ZIK (Trending ~22, lượt 194845) → kiểm phiên trình duyệt
  của Minsu còn sống → bật tự quét.

## 8. Ngoài phạm vi phần 1
Turbo Scanner (chưa có mẫu dòng); keyword / seller / ngách / AI agent / tra lại eBay (phần 2); giao diện riêng Walmart / AliExpress (phần 3 —
dữ liệu đã lưu); lịch sử số liệu theo ngày; sửa extension; đăng tự động lên eBay.
