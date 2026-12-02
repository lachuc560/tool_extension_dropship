# HANDOFF CHO CODEX TIẾP THEO — EBAY MANAGER / MANUSOPS

Ngày bàn giao: 2026-08-31  
Workspace nguồn: `/Users/loveminsu/Desktop/Ebay-Manager-Grok`  
Nhánh hiện tại: `main`  
Commit nền gần nhất: `14f7f251ab26`  
Website production hiện tại: `https://manusops.com`

## 1. Đọc phần này trước

- Working tree hiện có nhiều thay đổi chưa commit từ nhiều đợt phát triển. **Trạng thái file hiện tại mới là bản đúng để tiếp tục**, không được reset hoặc checkout đè các thay đổi này.
- Không đưa `.env`, token, API key, mật khẩu VPS hoặc `keys/token-encryption.key` vào commit, chat hay gói bàn giao.
- UI hiển thị cho người dùng phải dùng tiếng Việt; từ chuyên ngành như eBay, listing, SKU, POD, Dropship, Cloudflare, AI và item specifics có thể giữ nguyên.
- AI chỉ tạo đề xuất. Nhân viên phải duyệt và bấm áp dụng.
- Listing chỉ được tạo dưới dạng nháp; tuyệt đối không tự publish lên eBay.
- Không sửa business logic/API hiện có nếu công việc chỉ là polish UI.

## 2. Kiến trúc dự án

| Phần | Thư mục | Công nghệ |
|---|---|---|
| Backend/API | `src/EbayManager.Api` | ASP.NET Core / .NET 10, EF Core, PostgreSQL, Hangfire, Redis, SignalR |
| Kiểm thử backend | `tests/EbayManager.Api.Tests` | xUnit, WebApplicationFactory |
| Web app | `frontend` | React, TypeScript, Vite, TanStack Query, Ant Design Select/theme |
| Chrome Extension | `extension` | Manifest V3, TypeScript, esbuild |
| Triển khai | `docker-compose.prod.yml`, `deploy`, `scripts` | Docker Compose, Caddy/nginx |
| Thiết kế/đặc tả mới | `docs/plans` | Tài liệu luồng Extension và kế hoạch triển khai |

Điểm vào chính:

- Backend: `src/EbayManager.Api/Program.cs`
- Frontend: `frontend/src/App.tsx`
- Layout/design system: `frontend/src/components/AppLayout.tsx`, `frontend/src/tokens.css`, `frontend/src/index.css`
- Extension popup: `extension/popup.html`, `extension/popup.css`, `extension/src/popup.ts`
- Extension extractor: `extension/src/extract.ts`

## 3. Tính năng và luồng Extension vừa hoàn thiện

Luồng đã chốt với chủ dự án:

1. Nhân viên mở trang sản phẩm và mở Extension.
2. Chọn Kho **POD** hoặc **Dropship**.
3. Extension đọc dữ liệu và hiển thị preview để nhân viên kiểm tra.
4. Bấm nhập; backend lập tức tạo một snapshot nguồn và một sản phẩm trong kho dùng chung.
5. Ảnh được chuyển sang Cloudflare, AI tạo đề xuất title/description/item specifics ở background.
6. Nhân viên mở chi tiết sản phẩm, so sánh bản gốc với đề xuất AI và bấm **Duyệt & áp dụng đề xuất AI**.
7. Chỉ sau khi ảnh và AI đã sẵn sàng, đồng thời nhân viên đã duyệt, sản phẩm mới được chọn shop.
8. Có thể chọn nhiều sản phẩm và nhiều shop. UI hiển thị công thức `số sản phẩm × số shop = số listing nháp`.
9. Tạo listing nháp, không tự đăng eBay.

Phân loại nguồn:

- POD: eBay, Etsy, Amazon và website sản phẩm khác.
- Dropship ưu tiên: Walmart, Amazon, Zoro và AliExpress. Extractor cũng giữ các nguồn cũ còn hợp lệ để không phá workflow.
- Kho dùng chung cho nhiều nhân viên. Import trùng được phép; backend lưu fingerprint để nhóm/lọc trùng sau này.

## 4. Backend đã làm

Các phần chính:

- `SourceProductService` tạo `SourceProduct` và `Product` ngay khi Extension import.
- Dữ liệu crawl có `ItemSpecificsJson` và `Fingerprint`.
- Product có trạng thái xử lý ảnh/AI, lỗi xử lý, đề xuất AI, cảnh báo và thời điểm nhân viên duyệt.
- `ProductEnrichmentService` + `ProductEnrichmentJob` xử lý nền bằng Hangfire.
- Extension import chỉ rehost ảnh qua Cloudflare; không tự ý thay đổi ảnh gốc bằng AI.
- API mới:
  - `POST /api/products/{id}/enrichment/retry`
  - `POST /api/products/{id}/ai/apply`
- `ListingService` chặn tạo listing từ sản phẩm Extension nếu Cloudflare/AI chưa xong hoặc chưa được người duyệt.
- Duplicate import tạo các sản phẩm riêng, đúng yêu cầu kho dùng chung.
- Migration mới: `src/EbayManager.Api/Data/Migrations/20260831030942_AddDirectImportEnrichment.cs`.

Các file trung tâm:

- `src/EbayManager.Api/Entities/ProcessingStatus.cs`
- `src/EbayManager.Api/Entities/Product.cs`
- `src/EbayManager.Api/Entities/SourceProduct.cs`
- `src/EbayManager.Api/Features/Products/ProductEnrichmentState.cs`
- `src/EbayManager.Api/Features/Products/ProductEnrichmentService.cs`
- `src/EbayManager.Api/Features/Products/ProductEnrichmentJob.cs`
- `src/EbayManager.Api/Features/Products/ImageProcessingService.cs`
- `src/EbayManager.Api/Features/SourceProducts/SourceProductService.cs`
- `src/EbayManager.Api/Features/Listings/ListingService.cs`

## 5. Extension đã làm

Phiên bản hiện tại: `0.8.0`.

- Popup được thiết kế lại theo dạng quy trình 2 bước, tiếng Việt, gọn và phù hợp kích thước popup Chrome.
- Hiển thị tình trạng kết nối, team, kho đang chọn, nguồn, ảnh, tiêu đề, giá, số biến thể và số item specifics.
- POD/Dropship tách rõ; POD có lựa chọn loại sản phẩm.
- Import thành công trả link mở đúng sản phẩm trong Kho sản phẩm.
- `extract.ts` đọc thêm brand, model, MPN, SKU, UPC/EAN/GTIN, màu, chất liệu, kích thước, tình trạng, availability, specs table/dl và variants tùy site.
- UI thông báo rõ Cloudflare + AI tiếp tục xử lý ở server.

Build Extension:

```bash
cd extension
npm ci
npm run build
```

Load unpacked trong Chrome bằng **thư mục `extension`**, không chọn riêng `dist`.

## 6. Frontend đã làm

- Kho sản phẩm có KPI: tổng, đang xử lý, cần duyệt AI, sẵn sàng listing, cần xử lý lỗi.
- Có bộ lọc trạng thái enrichment.
- Dòng sản phẩm hiển thị trạng thái Cloudflare/AI và chặn thao tác listing khi chưa sẵn sàng.
- Chi tiết sản phẩm hiển thị stepper Snapshot → Cloudflare → AI.
- Có so sánh bản gốc/đề xuất AI, preview item specifics, cảnh báo, nút thử lại và nút duyệt AI.
- Đã sửa preview description để không hiển thị thẻ HTML thô.
- Bulk push hiển thị `N sản phẩm × M shop = X listing nháp` và chỉ nhận sản phẩm đã sẵn sàng.
- Trang Crawler được viết lại để giải thích đúng luồng import trực tiếp vào kho.
- Các vùng mới đã được Việt hóa; một số màn cũ trong toàn hệ thống vẫn còn chuỗi tiếng Anh và nên được Việt hóa dần, không đổi business logic.

Các file trung tâm:

- `frontend/src/pages/ProductsPage.tsx`
- `frontend/src/pages/ProductDetailPage.tsx`
- `frontend/src/pages/CrawlerPage.tsx`
- `frontend/src/pages/SourceProductsPage.tsx`
- `frontend/src/components/BulkPushPanel.tsx`
- `frontend/src/types.ts`
- `frontend/src/index.css`

## 7. Kết quả kiểm thử tại thời điểm bàn giao

Đã chạy thành công:

- Backend build: 0 warning, 0 error.
- Backend tests: **115/115 passed**.
- Frontend lint: passed.
- Frontend tests: **10/10 passed**.
- Frontend production build: passed.
- Extension TypeScript check + build: passed.
- `git diff --check`: passed.
- Đã kiểm tra giao diện local bằng trình duyệt ở kích thước desktop và popup Extension 430 × 760.
- Đã kiểm tra thao tác duyệt AI chuyển sản phẩm sang `ReadyToList`.
- Đã kiểm tra chọn 1 sản phẩm × 2 shop hiển thị đúng 2 listing nháp.

Lệnh chạy lại:

```bash
dotnet build src/EbayManager.Api/EbayManager.Api.csproj --no-restore
dotnet test tests/EbayManager.Api.Tests/EbayManager.Api.Tests.csproj --no-restore

cd frontend
npm ci
npm run lint
npm test -- --run
npm run build

cd ../extension
npm ci
npx tsc --noEmit
npm run build
```

## 8. Việc Codex tiếp theo nên làm

Ưu tiên theo thứ tự:

1. Test Extension thủ công trên ít nhất hai sản phẩm thật cho mỗi nguồn chính; một sản phẩm có variants và một sản phẩm không có variants.
2. Cấu hình Cloudflare Images và AI thật trên môi trường staging, test retry/error/partial success. Không log token hoặc dữ liệu nhạy cảm.
3. Kiểm tra chất lượng prompt AI theo POD và Dropship; giữ nguyên cơ chế người duyệt.
4. Hoàn thiện màn tạo listing nháp nếu cần thêm mapping category/policy theo shop; không auto-publish.
5. Việt hóa các chuỗi tiếng Anh còn lại trong các màn cũ.
6. Bổ sung UI lọc/nhóm duplicate dựa trên `Fingerprint`; không xóa duplicate tự động.
7. Test responsive tablet cho bảng dữ liệu, drawer và bulk panel.
8. Chỉ deploy production sau khi backup DB và xác nhận đủ env Cloudflare/AI.

## 9. Env cần có khi chạy thật

Xem `.env.example` và `docs/DEPLOY-SERVER.md`. Những biến liên quan luồng mới gồm:

- `CLOUDFLARE_ACCOUNT_ID`
- `CLOUDFLARE_IMAGES_TOKEN`
- `CLOUDFLARE_IMAGES_DELIVERY_BASE`
- `AI_API_KEY`
- `AI_IMAGE_ENDPOINT` / `AI_IMAGE_MODEL` nếu dùng xử lý ảnh thủ công

Ngoài ra vẫn cần PostgreSQL, Redis, JWT, token encryption và eBay OAuth như hệ thống cũ.

Không lấy bí mật từ tài liệu/chat cũ; hãy dùng secret đang được quản lý trên server hoặc tạo mới theo quy trình an toàn.

## 10. Tài liệu liên quan

- `AGENTS.md`: quy tắc bắt buộc của repo.
- `docs/plans/2026-08-31-extension-product-import-design.md`: thiết kế đã duyệt.
- `docs/plans/2026-08-31-extension-product-import-plan.md`: kế hoạch triển khai.
- `docs/DEPLOY-SERVER.md`: triển khai server.
- `HANDOFF-EXTENSION.md`: lịch sử/gotcha của Extension; một số mô tả cũ trước v0.8.0 chỉ dùng để tham khảo.
- `docs/RELEASE-NOTES.md`: lịch sử release.

## 11. Trạng thái production

Code trong gói bàn giao là bản mới nhất ở local và đã được kiểm thử như trên. Không mặc định rằng production `manusops.com` đang chạy đúng bản này. Trước khi deploy phải kiểm tra release hiện tại, backup DB, chạy migration và smoke test đăng nhập/API/Extension.
