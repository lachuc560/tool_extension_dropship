# HANDOFF CHÍNH THỨC CHO AI CODE — MANUSOPS / EBAY MANAGER

**Ngày tạo:** 2026-09-03  
**Source of truth:** nội dung trong gói `ebay-manager-tool-AI-review-*.tar.gz`  
**Website hiện tại:** `https://manusops.com`  
**Ngôn ngữ sản phẩm:** tiếng Việt

## 1. Bắt đầu ở đây

Đây là handoff mới nhất và là tài liệu ưu tiên cao nhất trong gói bàn giao. Các file
`HANDOFF*.md` cũ không được đưa vào gói để tránh dùng nhầm trạng thái lịch sử.

Snapshot được tạo từ working tree hiện tại trên nhánh `main`. Mã commit nền chính xác
được sinh tự động trong `AI-REVIEW-MANIFEST.txt`. Working tree có thể chứa thay đổi
chưa commit; trạng thái file trong gói là bản cần review. Không reset hoặc phục dựng
theo commit nền.

Đọc theo thứ tự:

1. `AGENTS.md` — quy tắc bắt buộc.
2. File này — trạng thái toàn hệ thống.
3. `HANDOFF-UI-UX-AI-REVIEW.md` — chuẩn review và sửa UI/UX toàn hệ thống.
4. `extension/HANDOFF-AI-REVIEW.md` — hợp đồng riêng của Extension.
5. `docs/plans/2026-08-31-extension-product-import-design.md` — luồng đã duyệt.
6. `docs/superpowers/plans/2026-09-03-AI-review-completion.md` — kế hoạch review và hoàn thiện.
7. `docs/DEPLOY-SERVER.md` — quy trình triển khai.

## 2. Sản phẩm đang xây dựng

ManusOps là hệ thống vận hành eCommerce nhiều nhân sự, tập trung eBay. Một team dùng
chung kho sản phẩm, cửa hàng, đơn hàng, hội thoại, task và dữ liệu tài chính. Hai
workspace **POD** và **Dropship** dùng chung hạ tầng nhưng tách luồng dữ liệu bằng
`Channel`.

Phạm vi hiện có:

- Team, thành viên, vai trò, phạm vi cửa hàng và audit log.
- Kết nối eBay OAuth, sức khỏe tài khoản và đồng bộ nền.
- Kho nguồn, kho sản phẩm, template, listing nháp và chọn nhiều sản phẩm × nhiều shop.
- Đơn hàng, tracking, hội thoại, ghi chú nội bộ và task theo workflow Support → Fulfillment/Tài Nguyên.
- Settlement, payout, COGS và báo cáo doanh thu/lợi nhuận theo dữ liệu có thật.
- Cảnh báo trong website; chưa triển khai Telegram, email hoặc browser push.
- Chrome Extension nhập sản phẩm từ website nguồn vào kho dùng chung.
- Docker Compose production với web, API, PostgreSQL, Redis và Caddy.

## 3. Kiến trúc và điểm vào

| Phần | Thư mục | Công nghệ / điểm vào |
|---|---|---|
| API | `src/EbayManager.Api` | ASP.NET Core .NET 10, EF Core, PostgreSQL, Hangfire, Redis, SignalR; `Program.cs` |
| Backend tests | `tests/EbayManager.Api.Tests` | xUnit + WebApplicationFactory |
| Web | `frontend` | React, TypeScript, Vite, TanStack Query, Ant Design; `src/App.tsx` |
| Design system | `frontend/src/components`, `frontend/src/tokens.css` | `AppSelect`, `MetricCard`, `SourceIdentity`, layout dùng chung |
| Extension | `extension` | Chrome MV3, TypeScript, esbuild; `src/popup.ts`, `src/extract.ts` |
| Deploy | `docker-compose.prod.yml`, `deploy`, `scripts` | backup, build, migration, health check |

Không scaffold lại dự án và không thay API/data flow chỉ để đổi UI.

## 4. Luồng Extension → kho → listing đã chốt

1. Nhân viên mở trang sản phẩm và Extension tự đọc preview.
2. Nhân viên chọn kho POD hoặc Dropship; POD chọn thêm loại 2D/3D/Poster.
3. Nhân viên bấm nhập. Extension gọi `POST /api/source-products/import` bằng API key cá nhân.
4. Server lưu snapshot nguồn và tạo ngay một Product trong kho chung của team.
5. Hangfire tải/làm sạch ảnh, rehost lên Cloudflare Images và tạo đề xuất AI.
6. Nhân viên đối chiếu dữ liệu gốc với đề xuất AI rồi bấm áp dụng.
7. Chỉ khi ảnh `Ready`, AI `Ready` và nội dung đã được người duyệt thì sản phẩm mới được chọn shop.
8. Người dùng chọn nhiều sản phẩm và nhiều shop; hệ thống tạo listing nội bộ ở trạng thái `Draft`.
9. Publish eBay là hành động riêng do người dùng chủ động bấm. Không có auto-publish.

Import trùng được phép. `Fingerprint` dùng để nhóm/lọc sau, không tự xóa dữ liệu.

### Nguồn hỗ trợ

- POD: eBay, Etsy, Amazon, Website có dữ liệu Product JSON-LD/Open Graph.
- Dropship: Walmart, Amazon, Zoro, AliExpress, Staples, eBay.
- Không có LotusBay hoặc Williams Sonoma.

## 5. Hợp đồng API chính của luồng crawl

| Endpoint | Auth | Mục đích |
|---|---|---|
| `GET /api/extension/ping` | `X-Api-Key` | Kiểm tra API key, người dùng và team |
| `POST /api/source-products/import` | `X-Api-Key` | Lưu snapshot + tạo Product + enqueue enrichment |
| `GET /api/source-products` | JWT | Danh sách snapshot theo team/channel |
| `GET /api/products` | JWT | Kho sản phẩm theo team/channel |
| `POST /api/products/{id}/enrichment/retry` | JWT | Chạy lại phần enrichment lỗi |
| `POST /api/products/{id}/ai/apply` | JWT | Người dùng áp dụng đề xuất AI |
| `POST /api/listings/bulk` | JWT | Tạo ma trận listing nháp product × shop |

Payload Extension gồm `source`, `sourceProductId`, `sourceUrl`, `title`, `description`,
`price`, `currency`, `images`, `variants`, `itemSpecifics`, `raw`, `channel` và
`podKind` khi là POD. API import giới hạn request 1 MB và có rate limit.

## 6. Quy tắc không được phá

- AI chỉ đề xuất; nhân viên duyệt và áp dụng.
- Không tự publish/list/submit lên eBay. eBay mặc định Sandbox.
- Không cho chọn shop trước khi Cloudflare + AI hoàn tất và người dùng duyệt.
- Mọi query/mutation phải giữ team scope, RBAC và audit hiện tại.
- API key Extension chỉ nhận qua header; Cloudflare/AI/eBay secret chỉ ở server.
- Không đưa `.env`, token, mật khẩu hoặc `keys/token-encryption.key` vào source, log, chat hay package.
- Không đổi dữ liệu lỗi/không biết thành số 0 hoặc trạng thái thành công giả.
- Không tự xóa import trùng.
- UI người dùng là tiếng Việt, responsive desktop/tablet và giữ mật độ dữ liệu cao nhưng dễ đọc.

## 7. Trạng thái kiểm chứng tại lúc bàn giao

Đã chạy lại ngày 2026-09-03 trên snapshot này:

- Backend: **115/115 test passed**.
- Frontend: lint passed; **13/13 test passed**; production build passed.
- Extension 0.8.0: **3/3 test passed**; TypeScript check passed; esbuild passed.

Các kiểm tra trên chứng minh source build/test được tại local, không chứng minh kết nối
production Cloudflare, AI hoặc eBay đang đúng. AI phải giữ phân biệt này trong báo cáo.

Lệnh baseline:

```bash
dotnet test EbayManager.slnx --no-restore

cd frontend
npm ci
npm run lint
npm test -- --run
npm run build

cd ../extension
npm ci
npm test -- --run
npx tsc --noEmit
npm run build
```

## 8. Việc AI cần review và hoàn thiện

Ưu tiên theo thứ tự:

1. Chạy baseline, đọc diff/source hiện tại và báo lỗi thật trước khi sửa.
2. Mở rộng fixture test cho extractor Amazon, eBay, Walmart, Zoro, AliExpress, Staples và Website. Hiện test tự động mới phủ generic website/Etsy.
3. Test tay trên trang thật tối thiểu hai sản phẩm mỗi nguồn chính, gồm một sản phẩm có biến thể. Site nguồn thay DOM thường xuyên nên không suy luận “đã hỗ trợ” chỉ từ build xanh.
4. Kiểm thử staging cho Cloudflare Images và AI bằng secret do chủ dự án cung cấp; test cả retry, ảnh lỗi một phần, AI lỗi và sản phẩm chưa sẵn sàng.
5. Review mapping category/location/payment/fulfillment/return policy theo từng shop trước khi tạo draft.
6. QA toàn luồng bằng dữ liệu nhiều dòng ở desktop/tablet, keyboard/focus, empty/error/loading và tiếng Việt.
7. Chỉ khi có dữ liệu/scope riêng mới làm thêm return/dispute, carrier delivery hoặc import listing eBay có sẵn; không dựng dữ liệu giả để lấp màn hình.
8. Trước deploy: backup DB, giữ `.env` hiện tại trên server, chạy migration, health check và smoke test đăng nhập/API/Extension.

Chi tiết theo task nằm trong `docs/superpowers/plans/2026-09-03-AI-review-completion.md`.

## 9. Env và triển khai

Dùng `.env.example` làm danh sách biến, nhưng lấy giá trị thật từ secret manager/server,
không từ tài liệu cũ. Luồng mới cần đặc biệt kiểm tra:

- `CLOUDFLARE_ACCOUNT_ID`
- `CLOUDFLARE_IMAGES_TOKEN`
- `CLOUDFLARE_IMAGES_DELIVERY_BASE`
- `AI_API_KEY`
- `AI_IMAGE_ENDPOINT`, `AI_IMAGE_MODEL` nếu dùng xử lý ảnh chủ động
- `EBAY_ENVIRONMENT=Sandbox` cho tới khi chủ dự án yêu cầu rõ ràng chuyển Production

Triển khai theo `docs/DEPLOY-SERVER.md`. Không xem package build thành công là bằng chứng
production đã cập nhật; phải có output health mới từ server.

## 10. Kết quả bàn giao ngược mong đợi từ AI

AI trả lại:

- Danh sách lỗi/rủi ro tìm thấy, mức độ và bằng chứng.
- File đã sửa và lý do.
- Kết quả test tự động + nguồn đã test tay.
- Mục nào còn phụ thuộc credential/quyết định nghiệp vụ.
- Gói release sạch cùng SHA-256 nếu được yêu cầu deploy.
- Không deploy production hoặc bật eBay Production nếu chưa có yêu cầu trực tiếp.
