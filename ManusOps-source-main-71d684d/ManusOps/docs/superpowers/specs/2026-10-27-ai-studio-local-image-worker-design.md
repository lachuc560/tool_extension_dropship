# AI Studio — tách hình in áo POD + vẽ lại áo trải phẳng, chạy trên máy Mac (worker cục bộ)

Ngày: 2026-10-27 · Người viết: AI (Opus 5.5) · Trạng thái: **chờ Minsu duyệt**.
Nền: AI Studio đã có thư viện template mockup, trình sửa Konva, ảnh main 1600×1600 lưu VPS `/media` (`2026-10-11-ai-studio-design.md`, mục "Không làm: xóa nền
ảnh không trắng, AI vẽ ảnh" — spec này làm phần đó). Đã có hàng việc `AgentTasks` + khóa `UserApiKeys.Kind` cho Muse / Grokbot / extension
(`2026-10-11-trending-research-agent-design.md` §5).

## 1. Đã thử thực tế (2026-10-27, máy Mac M2 Pro, ảnh mockup áo xám có người mặc + áo khoác)
| Cách | Kết quả | Thời gian |
|---|---|---|
| backgroundremover (U2Net), rembg isnet | Mất chữ "NEVER GO" và dải màu, chỉ giữ người lính | ~4 s |
| rembg BiRefNet-general | Giữ đủ hình in nhưng giữ cả người mẫu, áo khoác | ~14 s |
| SAM + điểm chỉ áo | Bỏ được áo khoác / tường, còn sót cổ người mẫu; cần chấm điểm tay | ~10 s |
| **Lọc theo màu vải** (không AI): mặt nạ = điểm khác màu vải > ngưỡng, trộn ngược màu vải ở mép | **Giữ đủ chữ trên, dải màu, tranh, chữ dưới** — ngang ChatGPT | < 1 s |
| **Real-ESRGAN x4plus** (spandrel, MPS) trên hình in 370×408 | 1480×1632, nét hơn rõ so với phóng thường, hết vết JPEG; vân "distressed" bị mịn bớt | 5,4 s |
| **FLUX.2 klein 4B** (`~/AI-Tools/flux2`, ảnh gốc làm `--ref`) → BiRefNet tách nền | Áo trải phẳng nền trắng, chữ đúng chính tả, dải màu đúng; mặt người trong tranh đổi nhẹ (ảnh **vẽ lại**) | ~150 s / ảnh + ~30 s nạp |
| ChatGPT (đối chứng) | Bản áo vẽ lại + bản hình in tách; 15 phút, không tải file về được bằng Chrome | 15 phút |

Kết luận: không có một mô hình "xóa nền" nào làm được cả hai việc. Tách bài toán:
**(A) hình in** = lọc theo màu vải + Real-ESRGAN; **(B) ảnh áo listing** = FLUX.2 klein vẽ lại + BiRefNet tách nền.
FLUX cần ~16 GB bộ nhớ hợp nhất + GPU Apple → **không chạy trên VPS**, phải chạy trên Mac của Minsu.

## 2. Phạm vi
Có: hai loại việc ảnh (`print_extract`, `shirt_redraw`) tạo từ AI Studio, worker Python trên Mac nhận việc qua API, trả ảnh lên VPS,
người duyệt rồi mới dùng; xuất file in 4500×5400 / 300 ppi kèm chấm "độ phân giải thật"; làm hàng loạt ≤ 20 sản phẩm.
Không làm: vector hóa chữ (vtracer) — để sau; tự đăng / sửa listing; chạy FLUX trên VPS / dịch vụ trả phí; worker trên Windows / Linux.
Dùng nội bộ (Minsu chốt 2026-10-27) → không bị ràng buộc giấy phép thương mại của mô hình; vẫn ưu tiên bản mở (BiRefNet MIT, FLUX.2 klein 4B Apache 2.0,
Real-ESRGAN BSD).

## 3. Kiến trúc
```
 Trình duyệt (AI Studio)          VPS manusops.com (api + Postgres + /media)            Mac của Minsu (khi bật)
 ─ bấm "Tách hình in" /    POST   ─ AiImageJobs (Queued)                      claim     ─ workers/image-worker (Python, launchd)
   "Vẽ lại áo"            ─────►  ─ /api/worker/image-jobs/* (khóa ImageWorker) ◄──────  ─ tải ảnh nguồn qua API
 ─ xem tiến độ, duyệt,     ◄────  ─ lưu kết quả /media/ai-images/yyyy/MM/…      ─────►  ─ chạy: lọc màu / ESRGAN / FLUX / BiRefNet
   dùng làm ảnh / tải file        ─ kiểm ảnh tải lên (ImageSharp)              upload   ─ một việc một lúc
```
- Worker **chủ động gọi ra** VPS (HTTPS, poll 10 s) → không cần mở cổng trên Mac, không cần IP tĩnh.
- Mac tắt → việc nằm chờ; giao diện hiện "Máy xử lý ảnh đang tắt — lần cuối thấy 14:20". Không có đường dự phòng chạy trên VPS.

## 4. Dữ liệu
### 4.1 Bảng mới `AiImageJobs`
Không dùng chung `AgentTasks`: việc ảnh có tệp đầu ra, có bước người duyệt, người dùng xem danh sách riêng. Cách giữ chỗ (lease) chép từ `AgentTask`.
| Cột | Ghi chú |
|---|---|
| `Id`, `Type` (`PrintExtract` / `ShirtRedraw`), `Status` (`Queued` / `Leased` / `Done` / `Failed` / `Canceled`) | |
| `ProductId`, `SourceImageId` (ảnh của sản phẩm) | hoặc `SourceMediaPath` khi người dùng tải ảnh lên trực tiếp (`/media/ai-images/src/…`) |
| `OptionsJson` | xem §5; chụp lúc tạo việc |
| `CreatedByUserId`, `TeamId`, `BatchId?`, `CreatedAt` | quyền xem như sản phẩm |
| `LeasedByApiKeyId`, `LeaseUntil` (15 phút; worker gia hạn khi đang chạy), `Attempts` (lỗi 2 lần thì dừng), `Error`, `Version` (khóa lạc quan) | |
| `StartedAt`, `CompletedAt`, `WorkerSeconds`, `WorkerInfo` (model, máy) | để đo tốc độ |
### 4.2 Bảng mới `AiImageOutputs`
`Id`, `JobId`, `Kind` (`Preview` / `PrintFile` / `ShirtCutout`), `Variant` (0..n), `MediaPath`, `Width`, `Height`, `Bytes`, `EffectivePpi?`,
`Status` (`Pending` / `Approved` / `Discarded`), `ApprovedByUserId`, `ApprovedAt`. Tệp Discarded xóa khỏi `/media` sau 7 ngày (job nền hằng đêm).
### 4.3 Khóa worker
`ApiKeyKind.ImageWorker = 2`. Quản trị hệ thống tạo ở **AI Studio → Cài đặt AI → "Máy xử lý ảnh"**, khóa hiện một lần, Minsu tự chạy
`workers/image-worker/setup.sh` để dán khóa vào Keychain macOS (không ghi tệp, không dán vào chat). Khóa ImageWorker chỉ gọi được `/api/worker/image-jobs/*`;
khóa Extension / Agent gọi vào đó → 403. `LastUsedAt` của khóa = "lần cuối thấy máy".

## 5. Hai loại việc
### 5.1 `print_extract` — tách hình in
Đầu vào: ảnh mockup / ảnh chụp áo có hình in (có người mặc cũng được).
1. Tìm màu vải: trung vị các điểm ít bão hòa quanh khung giữa ảnh (worker); người dùng có thể **chấm 1 điểm vào vải** trên ảnh xem trước để ghi đè
   (`OptionsJson.fabricPoint`). Áo trắng / đen / màu đều chạy, chỉ cần hình in khác màu vải.
2. Mặt nạ = khác màu vải > ngưỡng (mặc định 45, chỉnh được 20–90) → đóng lỗ nhỏ → lấy mảng lớn nhất gần giữa → khung bao.
   Người dùng có thể **kéo khung** để giới hạn vùng (`OptionsJson.box`) khi máy bắt nhầm cổ áo, tay người.
3. Alpha mềm theo khoảng cách màu; trộn ngược màu vải ở mép để không còn quầng xám.
4. Real-ESRGAN x4 (mặc định `RealESRGAN_x4plus`; tùy chọn `x4plus_anime_6B` cho hình nét phẳng) chỉ trên RGB, alpha phóng Lanczos.
5. Xuất:
   - `Preview`: PNG trong, cạnh dài ≤ 1600 — để xem và ghép vào template mockup.
   - `PrintFile` (khi tích "Xuất file in"): canvas **4500×5400 px, PNG RGBA, sRGB, ghi 300 ppi** (pHYs 11811 px/m), hình in căn giữa,
     chiếm tối đa 4200 px ngang / 5100 px dọc, giữ tỉ lệ. Cỡ canvas chọn được: 4500×5400 (mặt trước chuẩn), 3600×4800, 2400×2400 (ngực trái) —
     danh sách trong cấu hình, không cứng trong code.
6. **Độ phân giải thật** (bắt buộc hiện cạnh nút tải): `ppi thật = bề ngang hình in trong ảnh gốc (px) ÷ bề ngang in (inch)`.
   Ví dụ ảnh thử: 370 px ÷ 14 inch ≈ **26 ppi thật** dù file có 4500 px. Nhãn: ≥ 200 "Đủ in", 120–199 "In tạm được", < 120 "Chỉ dùng thử mockup —
   cần file gốc hoặc vẽ lại". Thẻ "300 ppi" trong file chỉ là con số ghi kèm, không thêm chi tiết.

### 5.2 `shirt_redraw` — vẽ lại áo trải phẳng làm ảnh listing
Đầu vào: cùng ảnh trên. Tùy chọn: màu áo (mặc định "giữ như ảnh"), kiểu áo (T-shirt / hoodie / sweatshirt / tank), số phương án 1–4, seed.
1. FLUX.2 klein 4B, `--ref` = ảnh gốc, 1024×1024, 4 bước, prompt mẫu cố định (giữ trong worker, có phiên bản):
   *"Clean e-commerce product photo of exactly one {color} {type}, laid flat, front view, pure white background… exactly the same printed graphic
   as the reference image, same text, same colors, same layout."*
2. BiRefNet-general tách nền → `ShirtCutout` PNG trong (mỗi phương án một tệp).
3. Worker tự kiểm sơ bộ: ảnh không trống, áo chiếm 35–90% khung; lỗi thì làm lại 1 lần với seed khác.
4. Giao diện hiện cạnh ảnh gốc, nhãn rõ **"Ảnh AI vẽ lại — kiểm chữ và hình in trước khi dùng"**. Chữ do AI vẽ có thể sai chính tả, mặt người có thể khác.

## 6. API
### 6.1 Cho người dùng (`/api/ai-studio/image-jobs`, đăng nhập thường, quyền `EnsureCanOperate` + sản phẩm trong team)
| Endpoint | Việc |
|---|---|
| `POST` `{type, productId, sourceImageId \| upload, options}` | Tạo việc. Tối đa **20 việc đang chờ / người**, **100 việc / ngày / team** |
| `POST batch` `{type, productIds ≤ 20, options}` | Lô: lấy ảnh chính của từng sản phẩm |
| `GET ?productId=&status=` · `GET {id}` | Danh sách / chi tiết + outputs + "lần cuối thấy máy" |
| `POST {id}/cancel` · `POST {id}/retry` | Hủy việc chưa chạy xong / chạy lại với tùy chọn mới |
| `POST outputs/{id}/approve` · `POST outputs/{id}/discard` | Duyệt / bỏ |
| `GET outputs/{id}/download` | Tải PrintFile (tên tệp `{sku}-print-4500x5400.png`) |
### 6.2 Cho worker (`/api/worker/image-jobs`, header `X-Api-Key`, chỉ khóa ImageWorker, rate limit riêng)
| Endpoint | Việc |
|---|---|
| `POST claim` `{types, capabilities}` | Nhận ≤ 1 việc; giữ chỗ 15 phút |
| `GET {id}/source` | Tải ảnh nguồn (máy chủ đọc từ `/media` hoặc URL ảnh sản phẩm qua `ImageDownloader` chống SSRF) — worker không tự đi tải URL lạ |
| `POST {id}/heartbeat` `{stage}` | Gia hạn giữ chỗ + tiến độ ("Đang vẽ lại 2/4") |
| `POST {id}/outputs` (multipart, từng tệp ≤ 40 MB) | Máy chủ đọc lại bằng ImageSharp: PNG thật, đúng kích thước khai, ≤ 25 MP; bỏ metadata trừ pHYs / sRGB của PrintFile |
| `POST {id}/complete` · `POST {id}/fail` `{message, retryable}` | Kết thúc |

## 7. Giao diện (AI Studio)
- Trang sản phẩm trong AI Studio → thẻ ảnh có thêm hai nút: **"Tách hình in"**, **"Vẽ lại áo trải phẳng"**. Bấm → hộp tùy chọn (§5) → tạo việc.
- Khối **"Việc ảnh"**: hàng chờ, đang chạy (bước + %), xong, lỗi; chip trạng thái máy: "Máy xử lý ảnh: đang bật / tắt từ 14:20".
- Xem kết quả: ảnh gốc | kết quả trên nền ô caro / nền trắng / nền màu áo; phóng to 100%.
  - Hình in: nút **Duyệt**, **Tải file in** (kèm nhãn ppi thật), **Đưa vào mockup** (mở trình sửa template với hình in làm lớp ảnh).
  - Áo vẽ lại: chọn 1 phương án → **Dùng làm ảnh sản phẩm cho mockup** → mở trình dựng ảnh main hiện có (ảnh này thay cho ảnh cắt viền) →
    người bấm "Dùng làm ảnh chính" như cũ (1600×1600, ảnh gốc giữ nguyên).
- Không có gì tự ghi vào sản phẩm / listing. Đẩy lên eBay vẫn do người bấm Revise.
- Trang **Làm hàng loạt**: thêm thẻ "Ảnh AI" — chọn ≤ 20 sản phẩm, chọn loại việc, theo dõi tiến độ, duyệt từng ảnh.

## 8. Worker trên Mac (`workers/image-worker/`)
- Python 3.11, venv riêng; phụ thuộc: `rembg[cpu]` (BiRefNet), `spandrel` + `torch` (Real-ESRGAN, MPS), `opencv-python-headless`, `pillow`, `httpx`.
  FLUX gọi qua cài đặt sẵn `~/AI-Tools/flux2` (đường dẫn trong cấu hình), không cài lại ~16 GB.
- `setup.sh`: tạo venv, tải trọng số Real-ESRGAN (kiểm SHA-256 ghi sẵn), hỏi khóa ẩn → Keychain, cài launchd `com.manusops.image-worker`
  (chạy khi đăng nhập, tự khởi động lại khi chết, log `~/Library/Logs/image-worker.log`, xoay vòng 10 MB).
- Vòng chạy: claim → tải nguồn vào thư mục tạm riêng từng việc → chạy → upload → complete → xóa thư mục tạm. Một việc một lúc.
- Tài nguyên: giữ mô hình FLUX trong bộ nhớ khi còn việc `shirt_redraw`, nhả sau 10 phút rảnh. Pin < 20% và không cắm sạc → tạm không nhận việc FLUX.
- Không ghi khóa ra log; log chỉ có id việc, bước, thời gian.
- `image-worker doctor`: kiểm khóa, kết nối, MPS, trọng số, đường dẫn FLUX, chạy thử một ảnh mẫu.

## 9. Bảo mật / luật
- Khóa chỉ trong Keychain (Mac) và băm trong DB (VPS). Không vào `.env` dùng chung, không vào chat, không vào vault Obsidian.
- Máy chủ là nơi duy nhất quyết định tệp nào vào `/media`: kiểm định dạng, kích thước, số pixel; tên GUID; đường dẫn chặt như `FileMediaStore`.
- Cảnh báo cố định khi xem kết quả: hình có người thật / thương hiệu / nhân vật phim dễ bị VeRO; app không chặn, chỉ nhắc.
- Audit: `image_job.create`, `image_job.approve`, `image_job.download_print`, `worker.claim` / `complete` / `fail`.

## 10. Kiểm thử
- BE (xUnit): tạo việc (quyền team, hạn mức 20 / 100), lô ≤ 20; claim chỉ khóa ImageWorker (Extension / Agent → 403); hai worker claim cùng lúc chỉ một được;
  hết hạn giữ chỗ quay lại hàng; lỗi 2 lần dừng; upload sai định dạng / sai kích thước / > 25 MP bị từ chối; PrintFile giữ pHYs 300 ppi;
  duyệt / bỏ; dọn tệp Discarded.
- Worker (pytest, không cần GPU): lọc màu vải trên ảnh tổng hợp (áo xám + hình 3 màu) giữ đủ màu, mép không quầng; tính ppi thật; dựng canvas 4500×5400;
  vòng claim → complete với máy chủ giả.
- FE (vitest): nút tạo việc, chip trạng thái máy, nhãn ppi thật, duyệt / tải, "Đưa vào mockup".
- Kiểm tay: ảnh thử 2026-10-27 + 3 ảnh khác (áo trắng hình đen, áo đen hình trắng, ảnh áo trải phẳng thật) — lưu ảnh so sánh vào PR.

## 11. Chia đợt
1. **Đợt 1**: bảng + API + khóa ImageWorker + worker `print_extract` (lọc màu + ESRGAN + PrintFile) + giao diện trên trang sản phẩm.
2. **Đợt 2**: `shirt_redraw` (FLUX + BiRefNet) + "Dùng làm ảnh sản phẩm cho mockup".
3. **Đợt 3**: lô ≤ 20 trên trang Làm hàng loạt, dọn tệp, chấm điểm / kéo khung trên ảnh xem trước.

## 12. Cần Minsu chốt
1. Worker chạy trên Mac M2 Pro hiện tại, khi Mac tắt thì việc nằm chờ — OK?
2. Cỡ file in mặc định **4500×5400** (mặt trước 15×18 inch) và hai cỡ phụ 3600×4800, 2400×2400 — đúng nhà in đang dùng chưa?
3. Ngưỡng nhãn ppi thật: ≥ 200 "Đủ in", 120–199 "In tạm được", < 120 "Chỉ dùng thử mockup" — OK?
4. Hạn mức 20 việc chờ / người, 100 việc / ngày / team — OK?
5. Ai được duyệt ảnh: ai tạo việc thì duyệt, hay chỉ người duyệt như §5.3 spec trending (Admin / người được bật quyền)?
