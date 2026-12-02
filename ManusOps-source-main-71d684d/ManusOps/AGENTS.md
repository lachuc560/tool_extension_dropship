# Ebay-Manager-Grok

Ứng dụng web quản lý bán hàng eBay (API + React + Chrome extension).

- Code nằm trong thư mục này (`~/Projects/Ebay-Manager-Grok` — chuyển khỏi Desktop iCloud 2026-10-22 vì iCloud sinh file trùng "… 2" và làm chậm máy). Không scaffold lại. Remote chính thức: `github.com/gstarsabo56/Ebay-Manager-Grok` (private); commit xong thì push `main`.
- UI tiếng Việt. AI chỉ đề xuất; người duyệt mới lưu. Nút Submit/Publish trên eBay do người dùng bấm.
- Secret chỉ trong `.env` và `keys/`. Không dán token, Client Secret, mật khẩu vào chat.
- eBay mặc định Sandbox. Không tự bật Production.
- Extension crawl + import: sửa trong `extension/`. Tool dropship cũ vẫn ở `Tool-Grok/` (trong repo, git không theo dõi; `~/Desktop/Tool-Grok` là lối tắt tới đây).
- Báo cáo research/spy/listing pack không viết vào đây — để `Dropship-Grok/` (lối tắt sang Google Drive AI-OS, git không theo dõi). Riêng **tính năng** nguồn trending (kéo ZIK Analytics bằng tài khoản trả phí của Minsu; rủi ro điều khoản ZIK Minsu chịu — chốt 2026-10-10) nằm trong app: `docs/superpowers/specs/2026-10-10-zik-trending-design.md`.
- Trả lời tiếng Việt.
- Phân vai (Minsu chốt lại 2026-09-25): **AI code trực tiếp** mọi việc (kể cả tính năng nhiều file, migration, UI), tự kiểm tra, ghép `main`, deploy và kiểm production; nhánh `ai/<Task>-…`. Codex/Grok chỉ nhận việc khi Minsu giao rõ (đề bài `CODEX-TASKS-*.md` cũ vẫn là tài liệu tham khảo). Trước 2026-09-25: Codex code việc nặng, AI review.
