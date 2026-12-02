# Sản phẩm trending từ ZIK — Phần 1 — Kế hoạch thực hiện

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans (AI chạy inline trong phiên Minsu giao "chạy một mạch"). Steps dùng checkbox.

**Goal:** Máy chủ tự kéo Trending + Autopilot từ ZIK (tài khoản Minsu), tự quét theo lịch, và trang "Sản phẩm trending" để nhân viên chọn hàng Amazon đưa vào nguồn.

**Architecture:** `Integrations/Zik/ZikClient` (typed HttpClient, cookie tự quản, phiên mã hóa trong DB qua `IZikSessionStore`) ← `Features/Trending/ZikService` (đồng bộ, tự quét, trạng thái) ← 2 job Hangfire + `TrendingController`. Bảng `ZikConnections`, `ZikScans`, `TrendingItems` (migration `AddZikTrending`). `TrendingImportLinker` gắn vào luồng nhập extension. FE: `pages/TrendingPage.tsx` + `lib/trending.ts`.

**Tech Stack:** ASP.NET Core 10 + EF Core (Npgsql; test InMemory) + Hangfire; React 19 + TanStack Query + nền Aven (`src/ui`); xUnit + Vitest.

**Spec:** `docs/superpowers/specs/2026-10-10-zik-trending-design.md`

## Global Constraints
- UI tiếng Việt; dùng component `src/ui` (không thêm CSS nền; CSS trang có tiền tố `trend-`).
- Bí mật: `ZIK_EMAIL`/`ZIK_PASSWORD` chỉ đọc từ cấu hình; token + cookie lưu bằng `ITokenProtector`; **không log** token, cookie, mật khẩu, body đăng nhập.
- Không gọi lệnh xóa / tải lên eBay của ZIK. Không đụng eBay.
- Nhịp gọi ZIK ≥ 2 giây/lệnh (test đặt 0).
- **Điều chỉnh so với spec (thực nghiệm 2026-10-10):** `auth/refresh` trả lại token hiện tại (cùng `exp`), không gia hạn → token hết hạn thì
  thử refresh, refresh không ra token còn hạn → đăng nhập lại; **giãn tối thiểu 1 giờ** giữa hai lần đăng nhập (spec ghi 6 giờ — đổi vì token chỉ sống 5 giờ,
  6 giờ sẽ chặn mọi lượt đồng bộ). Sai mật khẩu → khóa đăng nhập tới khi bấm "Thử kết nối lại".
- **Bộ lọc tự quét mặc định (nới, AI chốt khi Minsu chưa chọn):** `supplier US, saleRange 30, priceFrom 15, priceTo 200, salesfrom 10, competitionfrom 3, numberOfProducts 100`.
- Quyền: Accountant 403 toàn bộ; Employee xem + đổi trạng thái; TeamAdmin/SystemAdmin thêm Đồng bộ ngay + Quét mới; SystemAdmin thêm cài đặt + kết nối lại.
- Một migration duy nhất cho cả phần 1.

---

### Task 1: Thực thể + DbContext + migration

**Files:** Create `src/EbayManager.Api/Entities/{ZikConnection,ZikScan,TrendingItem}.cs`; Modify `Data/AppDbContext.cs`; Create migration `AddZikTrending` (dotnet ef).

**Produces:** `enum TrendingSupplier { AmazonUS, AmazonUK, Walmart, AliExpress, Unknown }`, `enum TrendingOrigin { ZikTrending, ZikAutopilot }`,
`enum TrendingStatus { New, Shortlisted, Dismissed, Imported }`; `DbSet<ZikConnection> ZikConnections`, `DbSet<ZikScan> ZikScans`, `DbSet<TrendingItem> TrendingItems`.

- [ ] Viết thực thể đúng trường spec §3 (+ `ZikConnection.LastSyncRequestedAt`, `LoginBlocked`).
- [ ] Cấu hình: enum `HasConversion<string>().HasMaxLength(16)`, tiền `HasPrecision(18,2)`, % `HasPrecision(9,2)`, chuỗi có `HasMaxLength`
  (tiêu đề 500, URL 2000, ảnh 2000, id 40), JSON `text`; unique `TrendingItems(Supplier, EbayItemId)`, index `TrendingItems(Status, LastSeenAt)`,
  `TrendingItems(SupplierItemId)`, unique `ZikScans(ZikScanId)`.
- [ ] `dotnet ef migrations add AddZikTrending` → đọc file migration (chỉ 3 bảng mới) → `dotnet build`.
- [ ] Commit.

### Task 2: `ZikClient` + phiên

**Files:** Create `Integrations/Zik/{ZikOptions,ZikModels,IZikClient,ZikClient,ZikJson,IZikSessionStore}.cs`, `Features/Trending/DbZikSessionStore.cs`;
Test `tests/.../ZikClientTests.cs`, fixtures `tests/.../Fixtures/Zik/{login,trending,scans,scan-page,limits,start-scan}.json` (đã làm sạch).

**Produces:**
```csharp
public interface IZikClient {
  bool IsConfigured { get; }
  Task<ZikLimits> GetLimitsAsync(string tool, CancellationToken ct);
  Task<IReadOnlyList<ZikTrendingProduct>> GetTrendingProductsAsync(string sourceProduct, CancellationToken ct);
  Task<IReadOnlyList<ZikAutopilotScan>> GetAutopilotScansAsync(CancellationToken ct);
  Task<ZikAutopilotPage> GetAutopilotScanPageAsync(long scanId, int start, int length, CancellationToken ct);
  Task StartAutopilotScanAsync(ZikAutopilotFilters filters, CancellationToken ct);
  Task EnsureSessionAsync(bool allowLogin, CancellationToken ct); // dùng cho "kết nối lại"
}
public sealed class ZikException(string code, string message) : Exception(message) { public string Code { get; } }
// code: not_configured | login_failed | login_blocked | login_cooldown | http_error | bad_response
public record ZikSession(string? AccessToken, DateTimeOffset? AccessTokenExpiresAt, IReadOnlyDictionary<string,string> Cookies, DateTimeOffset? LastLoginAt, bool LoginBlocked);
public interface IZikSessionStore { Task<ZikSession> LoadAsync(CancellationToken ct); Task SaveAsync(ZikSession s, CancellationToken ct); Task RecordLoginErrorAsync(string? error, bool block, CancellationToken ct); }
```
Bản ghi DTO (record) đủ trường spec §1; `ZikAutopilotFilters` có `ToRequestBody()` sinh đúng 26 trường của body đã chụp.

Test (fake `HttpMessageHandler` ghi lại request; `ZikOptions.MinRequestInterval = 0`; `InMemoryZikSessionStore` trong test):
- [ ] chưa cấu hình → `IsConfigured=false`, gọi hàm → `ZikException("not_configured")`, không request nào.
- [ ] chưa có token → POST `auth/login` body `{email,password,sessionID:null,zuda:false}`, header Origin; lưu token + `exp` từ JWT + cookie từ `Set-Cookie`; lệnh sau mang `Bearer` + `Cookie`.
- [ ] token hết hạn → GET `auth/refresh`; `message` là JWT còn hạn → dùng, không đăng nhập.
- [ ] refresh trả token hết hạn / 401 → đăng nhập lại; nếu lần đăng nhập trước < 1 giờ → `login_cooldown`.
- [ ] 401 ở lệnh dữ liệu → refresh/đăng nhập một lần rồi gọi lại; vẫn 401 → `http_error`.
- [ ] đăng nhập 400/401 → `login_failed` + `RecordLoginErrorAsync(block:true)`; lần sau `login_blocked` không gọi mạng.
- [ ] parse trending (22 trường), scans, scan page; dòng thiếu `ebayId`/`itemId` bị bỏ và `SkippedRows++`; số dạng chuỗi vẫn đọc.
- [ ] `StartAutopilotScanAsync` gửi đúng body (so JSON với fixture `start-scan.json`).
- [ ] Không chuỗi token/mật khẩu nào xuất hiện trong `TestLogSink`.
- [ ] Commit.

### Task 3: `ZikService.SyncAsync` + `ZikSyncJob`

**Files:** Create `Features/Trending/{ZikService,ZikSyncJob,TrendingMapper}.cs`; Test `tests/.../TrendingSyncTests.cs`, `tests/.../FakeZikClient.cs`; Modify `CustomWebAppFactory.cs` (thay `IZikClient` bằng fake).

**Produces:** `Task<ZikSyncResult> SyncAsync(CancellationToken ct)` (`record ZikSyncResult(int Created, int Updated, int Skipped, int ScansPulled)`); `ZikSyncJob.Execute()` (`[AutomaticRetry(Attempts=0)] [DisableConcurrentExecution(1800)]`).

- [ ] Test: chưa cấu hình → không gọi gì, `LastSyncError` = null, kết quả 0.
- [ ] Test: trending 2 dòng → 2 `TrendingItems` (AmazonUS, `ZikTrending`, URL Amazon `/dp/{asin}`, URL eBay `/itm/{id}`); chạy lại → không trùng, `TimesSeen=2`, `LastSeenAt` mới, `Status` giữ nguyên (kể cả Dismissed).
- [ ] Test: scans: lượt cũ đã kéo đủ bị bỏ qua; lượt < 48 giờ kéo lại; phân trang 50 (fake 120 dòng → 3 trang); `ZikScans.ItemsPulled/PulledAt`; dòng `supplier=WAL` → `Walmart`.
- [ ] Test: ZIK lỗi → `LastSyncError` ghi thông điệp ngắn, job không ném.
- [ ] Commit.

### Task 4: Tự quét + quét tay

**Files:** Modify `ZikService.cs` (+ `StartScanAsync(bool manual, Guid? actorId)`, `RunAutoScanAsync`), Create `Features/Trending/ZikAutoScanJob.cs`; Test `tests/.../TrendingAutoScanTests.cs`.

- [ ] Test: tắt / chưa tới hạn / `scansLeft ≤ reserve` / `limitReached` → không quét; đủ điều kiện → `StartAutopilotScan` với bộ lọc lưu, tên `"ManusOps · <tên> · dd/MM"`, `LastAutoScanAt` cập nhật, `ZikScans.StartedByApp=true` (tìm lượt mới nhất cùng tên sau khi bắt đầu).
- [ ] Test: quét tay bỏ qua `reserve` nhưng `scansLeft = 0` → `AppException(409)`.
- [ ] Commit.

### Task 5: `TrendingImportLinker`

**Files:** Create `Features/Trending/TrendingImportLinker.cs`; Modify `Features/SourceProducts/SourceProductService.cs` (gọi sau khi lưu thành công ở mọi nhánh trả kết quả, bọc try/catch + log); Test `tests/.../TrendingImportLinkTests.cs`.

- [ ] Test: nhập Amazon ASIN trùng → `Imported` + `SourceProductId`; ASIN khác / nguồn Walmart với ASIN trùng → không đổi; linker lỗi (ném) → nhập vẫn 200.
- [ ] Commit.

### Task 6: `TrendingController` + đăng ký DI/Hangfire + `.env.example`

**Files:** Create `Features/Trending/{TrendingController,TrendingDtos,TrendingQueryService}.cs`; Modify `Program.cs`, `BackgroundJobs/HangfireRecurringJobs.cs`, `.env.example`; Test `tests/.../TrendingApiTests.cs`.

- [ ] Endpoint đúng spec §4 (PATCH không nhận `Imported`; bulk ≤ 200; sync từ chối nếu < 2 phút; settings kiểm khoảng).
- [ ] Test: lọc (status, search tên/ASIN, minSales, minProfit, price), sắp (`sales`, `profit`), phân trang, `counts` theo trạng thái; quyền (Accountant 403 mọi lệnh; Employee 403 sync/scan/settings); audit `trending.status`.
- [ ] `Program.cs`: `Configure<ZikOptions>` từ `ZIK_EMAIL`, `ZIK_PASSWORD`, `ZIK_BASE_URL`; `AddHttpClient<IZikClient, ZikClient>` handler `UseCookies=false`; scoped `ZikService`, `TrendingQueryService`, `TrendingImportLinker`, `IZikSessionStore`, 2 job.
- [ ] Hangfire: `trending-zik-sync` `15 */6 * * *`, `trending-zik-autoscan` `30 2 * * *`.
- [ ] Commit.

### Task 7: Giao diện

**Files:** Create `frontend/src/lib/trending.ts` (+ `.test.ts`), `frontend/src/pages/{TrendingPage.tsx,TrendingPage.css,TrendingPage.test.tsx,TrendingSettings.tsx}`; Modify `App.tsx` (route `dropship/trending`), `components/AppLayout.tsx` (mục "Sản phẩm trending" chỉ ở Dropship, ẩn với Kế toán).

- [ ] `lib/trending.ts`: kiểu dữ liệu, `trendKeywords(title)` (6 từ đầu có nghĩa), link PicClick / WatchCount / eBay đã bán / Terapeak, nhãn trạng thái + nguồn.
- [ ] Trang theo spec §5 (thanh ZIK, chips trạng thái có số, lọc, bảng, menu link, chọn nhiều + BulkBar, hộp xác nhận Quét mới, ngăn kéo cài đặt).
- [ ] Test: đang tải, chưa cấu hình, lỗi, có dữ liệu (giá Amazon → eBay, lãi/ROI), đổi trạng thái gọi PATCH, chọn nhiều gọi bulk, Quét mới hiện lượt còn, Employee không thấy nút Quét/Đồng bộ.
- [ ] `npm run lint && npx tsc -b && npm test && npm run build`.
- [ ] Commit.

### Task 8: Kiểm chứng + tài liệu + ghép
- [ ] `dotnet test` toàn bộ, FE toàn bộ.
- [ ] Ảnh 1440 + 390 bằng bản dựng tạm (fixture) → `releases/aven-shots/trending/`; xóa bản dựng tạm.
- [ ] Review code (subagent) → sửa.
- [ ] Ghi `HANDOFF-UX-TUNG-TRANG.md` (bảng tổng + mục Trending) + `LOI-CAN-SUA-20260904.md`; ghi điều chỉnh phiên 1 giờ vào spec.
- [ ] `git merge main` → kiểm lại → ở thư mục chính `git merge --no-ff ai/trending-zik` → push. **Không deploy.**
