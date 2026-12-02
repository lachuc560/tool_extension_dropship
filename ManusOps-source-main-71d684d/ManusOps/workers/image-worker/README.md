# podbatch — chạy lô ảnh mockup áo POD trên Mac

Đưa một danh sách link ảnh mockup áo, công cụ làm cho từng link:

1. **Tách hình in** khỏi áo bằng màu vải (không AI, < 1 giây), bỏ nền vải / người mẫu / áo khoác / nếp nhăn.
2. **Phóng to x4** bằng Real-ESRGAN (GPU Apple, vài giây).
3. **File in** 4500×5400 PNG trong, sRGB, ghi 300 ppi — kèm **ppi thật** (chi tiết thật có trong ảnh gốc) và nhãn
   "Đủ in" (≥ 200) / "In tạm được" (120–199) / "Chỉ dùng thử mockup" (< 120).
4. **Vẽ lại áo trải phẳng nền trắng** bằng FLUX.2 klein 4B (ảnh mockup làm tham chiếu), tách nền BiRefNet → PNG trong (~2,5 phút / ảnh).

Kết quả vào `~/Desktop/POD-Batch/` (đổi bằng `--out`): mỗi link một thư mục + `report.html` (mở bằng trình duyệt) + `report.csv`.

Spec dài hạn (đưa vào AI Studio, worker nhận việc qua API): `docs/superpowers/specs/2026-10-27-ai-studio-local-image-worker-design.md`.

## Cài (một lần mỗi máy)

```bash
cd ~/Desktop/Ebay-Manager-Grok/workers/image-worker && ./setup.sh
```

Cần Python 3.11 / 3.12. Bước vẽ lại dùng FLUX đã cài ở `~/AI-Tools/flux2` (skill `flux2-image`); máy chưa có thì chạy `--steps print`.

## Chạy

Danh sách: mỗi dòng một link ảnh (http/https) hoặc đường dẫn tệp trên máy. Muốn đặt tên thư mục: thêm tên sau dấu Tab hoặc dấu phẩy.
Dòng bắt đầu bằng `#` là ghi chú.

```text
https://i.etsystatic.com/…/il_1588xN.jpg	ao-meo-den
https://cdn.shopify.com/…/mockup.png, ao-cun
~/Downloads/mockup-3.jpg
```

```bash
podbatch run ~/Desktop/links.txt                    # làm hết danh sách rồi dừng
podbatch run ~/Desktop/links.txt --watch            # chạy cả ngày: 30 giây đọc lại danh sách một lần, link mới tự làm
podbatch run ~/Desktop/links.txt --steps print      # chỉ tách hình in + file in (nhanh)
podbatch report                                     # dựng lại report.html
```

- Chạy lại an toàn: link đã xong thì bỏ qua; link lỗi tạm (mạng, 429, 5xx) thử lại 1 lần; link hỏng / bị chặn thì bỏ (`--retry-failed` để thử lại).
- Khi đang chạy, Mac không ngủ (`caffeinate`), màn hình vẫn tắt được. Dừng: `Ctrl+C` (xong ảnh đang làm rồi mới dừng).
- FLUX nạp một lần, giữ trong bộ nhớ (~16 GB); rảnh 10 phút thì tự tắt (`--flux-idle`).
- Tùy chọn hay dùng: `--variants 1..4` (số phương án áo), `--garment tshirt|hoodie|sweatshirt|tank`, `--color "heather grey"`,
  `--print-size 4500x5400|3600x4800|2400x2400`, `--threshold 22` (giảm khi hình in nhạt gần màu vải, tăng khi dính nếp nhăn).

## Giới hạn

- File in tách từ ảnh mockup **hiếm khi đủ chất lượng in thật**: ảnh mockup thường chỉ có 300–600 px cho hình in. Phóng to làm nét hơn nhưng
  không tạo chi tiết thật — xem cột ppi thật. Muốn in thương mại cần file gốc hoặc vẽ lại.
- Phần hình in trùng màu vải thành trong suốt. Áo bị che / chụp nghiêng mạnh thì có thể tách thiếu hoặc dính vệt gấp: kiểm `report.html`.
- Ảnh "shirt_…" là ảnh AI **vẽ lại**: chữ, mặt người có thể khác bản gốc.
- Dùng nội bộ. Hình người thật / thương hiệu / nhân vật phim dễ bị VeRO nếu đem bán.

## Kiểm thử

```bash
.venv/bin/python -m pytest -q tests
```
