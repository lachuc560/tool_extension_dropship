# Aven — hợp đồng thị giác cho giao diện ManusOps (từ 2026-09-25)

Nguồn: dự án mẫu Minsu dựng bằng Grok (`qxgINrAFRxfiOmLV-grok-workspace.zip`, bản đầy đủ ở `releases/grok-workspace-ref/`, ngoài git).
Minsu chốt 2026-09-25: *"Update UI UX theo dự án này, tôi thấy đẹp và hợp lý."* Aven **thay** bộ token Polaris của đợt P0–P8.

| File | Dùng để |
|---|---|
| `AVEN-KIT.md` | Hướng dẫn gốc của kit (đổi tên từ `AI.md` để AI Code không tự nạp như chỉ dẫn dự án). Đọc mục Tokens, Hard rules, Shell, Page recipes. |
| `aven.css` | **Chỉ để tra giá trị** (màu, cỡ, bo, bóng). Không nạp vào app: trùng tên lớp `.workspace`, `.topbar`, `.drawer`, `.toast`, `.nav` với `ui/ui.css` và chứa màn demo không dùng. |
| `PROMPT.txt` | Lời dặn ngắn của kit. |
| `screens/*.png` | Ảnh chụp các màn Aven để so khi soát mắt: `qa-dashboard` (thẻ số liệu + bảng), `qa-home` (bảng luồng), `qa-messages` (hộp thư), `qa-drawer` (ngăn bên), `qa-inventory` (thẻ + tab gạt), `qa-modal`, `app-builder-built-mobile`. |

Đề bài triển khai: `CODEX-TASKS-20260925-AVEN-UI.md` ở gốc repo.
**Lệch duy nhất khỏi kit:** chữ đậm hơn để đạt tương phản 4.5:1 (bảng ở mục "Token" của đề bài); nền, tông màu, cỡ, bo, bóng giữ nguyên.
