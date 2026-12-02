# E4 — Cảnh báo item specifics trước khi tạo listing nháp

Phạm vi: chỉ E4, worktree `Ebay-Manager-Grok-e4`, nhánh `codex/E4-listing-aspect-gate`, base `1c92e0f` đã có E1.
Codex triển khai backend và kiểm chứng tổng thể; sub-agent Codex thực hiện frontend; reviewer Codex rà độc lập. Các agent dùng model kế thừa phiên hiện tại. AI review/ghép/deploy là bước riêng sau bàn giao.

## Đã triển khai

- Precheck nhận thêm danh mục chung và cấu hình danh mục/marketplace theo shop. Client cũ dùng `ebayAccountIds` vẫn hoạt động.
- Dùng nguyên `ResolveCategoryAsync` của E1: target → request → product → template. Gộp taxonomy theo `(marketplaceId, categoryId)` trong từng lượt precheck, kể cả kết quả lỗi. Đọc qua cache của `EbayTaxonomyService`.
- `NoCategory` khi chưa có danh mục dùng được; `MissingAspects` khi thiếu giá trị thuộc tính bắt buộc. `missingAspects: string[]` giữ thứ tự eBay, tối đa 5 tên; mọi item đều có mảng này.
- `warnings: string[]` giữ cảnh báo taxonomy; danh mục không hợp lệ chỉ cảnh báo nhóm đó. Khi provider không trả dữ liệu, không bịa tên ô thiếu và UI không hiển thị xanh “Sẵn sàng”. `Ok` vẫn có thể đi kèm warnings và chỉ nói về khả năng tạo nháp.
- Giao diện tô vàng thiếu thuộc tính, đỏ nhạt thiếu danh mục; tooltip giữ tên ô/lý do. Cả hai vẫn được tính và gửi tạo Draft. Dòng nhắc đếm sản phẩm duy nhất, không đếm trùng theo shop.
- Đổi danh mục chung, riêng từng shop hoặc áp dụng tất cả sẽ hủy precheck cũ, kể cả phản hồi đang chờ. Precheck chỉ gửi dữ liệu danh mục, tránh làm lỗi do giá/số lượng ngoài giới hạn .NET.
- Check liệt kê toàn bộ tên thiếu theo thứ tự eBay và hướng dẫn “Mở sản phẩm → khối Item specifics”. Ô có tên nhưng giá trị trống vẫn bị coi là thiếu.
- `BulkCreateAsync` đã trả category thực dùng từ L3/E1: không sửa lại, bổ sung test xác nhận cả bốn mức ưu tiên và trạng thái `Created`/`Draft`.

## Kiểm chứng trên máy này

| Bộ kiểm tra | Trước E4 | Sau E4 |
|---|---:|---:|
| Backend | 305/305 | 322/322 |
| Frontend | 110/110 | 124/124 |

Các lệnh đều kết thúc thành công:

```sh
dotnet test EbayManager.slnx --no-restore
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
```

Worktree mới chưa có assets NuGet, nên đã chạy `dotnet restore EbayManager.slnx` trước baseline thực tế; không thêm hoặc đổi dependency. Lượt `--no-restore` đầu chưa thực thi test không được tính là baseline.

TDD: 13 test backend E4 đỏ trước triển khai; 4 ca bổ sung từ review đỏ trước sửa. Frontend 11 test mới đỏ trước triển khai, 3 ca warning đỏ trước sửa; 2 assertion payload trong test hiện có cũng được kiểm đỏ. Các log trong `/tmp/e4-*-red.log`, `/tmp/e4-backend-final.log`, `/tmp/e4-frontend-focused.log`.

Các ca quan trọng đã kiểm: thiếu/đủ/giá trị trống của Author; danh mục rỗng cả template; 3 sản phẩm × 2 shop cùng danh mục gọi aspect 1 lần và kiểm version 1 lần; lần precheck kế dùng cache E1; nhóm marketplace riêng; tối đa 5 tên; check giữ toàn bộ thứ tự; bulk vẫn Draft; danh mục sai/cha/không tồn tại không làm mất nhóm hợp lệ; provider lỗi giữ cảnh báo. Test cũ về quyền, currency, readiness và duplicate vẫn xanh.

Reviewer đã kiểm lại hai lỗi về taxonomy và không còn finding cần sửa. Build baseline có hai warning có sẵn ở `InboxDuplicateThreadTests.cs` và `TeamPricingTests.cs`; frontend có warning môi trường Node về `--localstorage-file`, không gây test thất bại.

## Giao diện local, dữ liệu giả lập

Chrome headless dùng runtime Playwright đã có trên máy, ứng dụng Vite thực và API fixture local. Đã kiểm tên tooltip `Author, Language`, màu nền vàng `rgb(255, 241, 227)`, đỏ nhạt `rgb(254, 232, 235)`, nút “Tạo 2 bản nháp” vẫn bật, không có exception JavaScript chưa xử lý (`pageerror`). Backend realtime không chạy trong smoke nên SignalR ghi lỗi kết nối 502 và UI dùng polling; đây không phải kiểm chứng realtime. Không bấm tạo/publish trong smoke browser.

Ảnh là phần panel tại viewport rộng 1440 và 1180, cao 1800 để thanh bulk cố định không che nút. Ở 1180 bảng dùng cuộn ngang hiện có, ảnh đã cuộn sang cột kết quả precheck.

![BulkPushPanel tại 1440](evidence/e4-20260914/bulk-push-1440.png)

![BulkPushPanel tại 1180](evidence/e4-20260914/bulk-push-1180.png)

## File thay đổi

| File | Nội dung |
|---|---|
| `src/EbayManager.Api/Features/Listings/ListingDtos.cs` | Target precheck, category, missingAspects, warnings |
| `src/EbayManager.Api/Features/Listings/ListingService.cs` | Gộp taxonomy, outcome và thông báo check |
| `tests/EbayManager.Api.Tests/ListingAspectGateTests.cs` | 17 ca backend E4 mới |
| `tests/EbayManager.Api.Tests/FakeEbaySellClient.cs` | Cấu hình aspect theo market/category và bộ đếm version |
| `tests/EbayManager.Api.Tests/ListingPrecheckTests.cs` | Fixture category và hợp đồng response bổ sung |
| `tests/EbayManager.Api.Tests/ListingBulkPricingTests.cs` | Fixture có danh mục cho test currency |
| `frontend/src/components/BulkPushPanel.tsx` | Màu, tooltip, đếm cảnh báo, eligibility và snapshot category |
| `frontend/src/components/BulkPushPanel.css` | Màu NoCategory và dòng nhắc |
| `frontend/src/components/BulkPushPanel.test.tsx` | 14 ca UI mới |
| `frontend/src/components/BulkPushPricing.test.tsx` | Precheck không gửi giá quá giới hạn |
| `docs/E4-LISTING-ASPECT-GATE-20260914.md` | Báo cáo này |
| `docs/evidence/e4-20260914/bulk-push-1440.png` | Ảnh giao diện |
| `docs/evidence/e4-20260914/bulk-push-1180.png` | Ảnh giao diện |

## Ranh giới bàn giao

Không sửa `ProductEnrichmentState.CanCreateListing`, `ResolveCategoryAsync`, `ProductDetailPage.tsx`; không tạo `Features/Products/Aspects`. Không thêm thư viện hoặc migration. Không đụng `.env`/secret, giữ eBay Sandbox, không tự Publish/List. Chỉ commit trên nhánh E4; không push, merge hoặc deploy. Chưa xác minh provider eBay thật; các kết quả trên là kiểm chứng local/fake.
