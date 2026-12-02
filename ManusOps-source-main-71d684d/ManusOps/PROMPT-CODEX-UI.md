# Prompt Codex — làm lại UI/UX eBay Manager

Copy từ **PROMPT BẮT ĐẦU** đến **PROMPT KẾT THÚC**. Làm xong gửi diff/`frontend/` lại Grok.

---

# PROMPT BẮT ĐẦU

Bạn là product designer + frontend engineer. **Chỉ làm UI/UX frontend** của eBay Manager đã có. Không scaffold lại backend. Không phá API trừ khi thiếu field JSON (thêm optional).

Workspace: `~/Desktop/Ebay-Manager-Grok`. App: `frontend/` (React + TS + Vite + TanStack Query + React Router). `frontend/src/index.css` được viết lại hết.

## Tinh thần — đọc kỹ

Người dùng **không muốn clone** dashboard/menu của tool khác (DoctorX hay bất kỳ SaaS nào). Screenshot/spec cũ chỉ để hiểu *nhóm việc* người bán eBay cần (đơn, listing, tiền, chat, tài khoản). Bạn phải **tự thiết kế** information architecture, layout, mật độ, hierarchy cho **đúng tool này**.

Làm sai nếu: copy sidebar nhiều tầng, copy 6 KPI + 8 widget xếp y chang, copy thẻ gói Pack, copy greeting “welcome back”, copy badge kênh TikTok/Etsy/Amazon.

Làm đúng nếu: nhìn việc thật của app (OAuth shop, import nguồn, product, publish Sandbox, order sync, inbox) rồi sắp menu/màn hình cho nhanh, ít click, nhìn đắt.

Tham khảo *cảm giác* sạch của Linear/Stripe (khoảng trắng, type, 1 accent) — không sao chép component.

Tiếng Việt. eBay **Sandbox**. Không tự Submit listing.

## App này làm gì (để bạn tự tối ưu)

Luồng chính đã chạy:

1. Đăng nhập JWT → team/user.
2. Kết nối shop eBay OAuth Sandbox.
3. Import sản phẩm nguồn (extension) → product → AI đề xuất (người duyệt mới lưu).
4. Tạo listing draft → publish Hangfire → revise/end.
5. Order sync + inbox/chat.
6. Dashboard đọc `/api/dashboard/summary?days&shopId&userId`.

Việc hằng ngày: **xử lý đơn, đăng/sửa listing, xem tiền, trả lời buyer, quản lý người/shop**. Menu phải phục vụ 5 việc đó, không phải catalog tính năng.

## Cấm

- Khuyến mãi / Giảm giá / Flash Deal / campaign marketing — xóa nav và xóa route `/marketing/*`
- Billing, bảng giá, hóa đơn, “Pack 20 shop”
- Fake số, fake bảng xếp hạng hoành tráng khi không có data
- Password/API key trong UI
- Animation loè; tối đa 150–200ms
- Icon emoji. Dùng 1 bộ SVG stroke

Giữ: AuthContext, `api/client.ts`, proxy `/api`, SignalR, query `days/shopId/userId`, mọi page đang chạy (Orders, Listings, Products, Source, Inbox, Ebay accounts, Teams, Users, Settings, details).

## 1. Menu — đề mục lớn do product quyết định

Sidebar **phẳng**. Năm việc lớn là hàng nav cấp 1 (cùng visual weight với Dashboard). Sub chỉ khi thật sự thuộc việc đó:

```
[logo] eBay Manager          → /

Dashboard                    → /

Orders                       → /orders
Listing                      → /listings
    Sản phẩm                 → /products
    Nguồn hàng               → /source-products
    Cửa hàng                 → /ebay-accounts
Chat                         → /inbox     (badge unreadMessages)
Finance                      → /finance
    Giá vốn                  → /finance/cogs          (nếu chưa có data: page thật, KPI từ dashboard, CTA điền cost)
    Settlement               → /finance/settlements   (trang giải thích chưa nối Finances API — không bảng giả)
Account
    Thành viên               → /users
    Team                     → /teams
    Cài đặt                  → /settings
```

Bạn **được** đổi thứ tự sub, copy, grouping visual (divider, spacing) nếu thấy hợp lý hơn — miễn 5 đề mục lớn vẫn là Orders, Listing, Finance, Chat, Account (+ Dashboard).

Không nhét Template/POD/Kho/Analytics/Lịch vào sidebar. Route stub cũ không link từ nav.

Cấp 1: type lớn, weight 600. Sub: nhỏ hơn, indent. Chat badge số.

## 2. Tự thiết kế shell

`AppLayout.tsx` — bạn quyết định:

- Width sidebar, collapsible, mobile drawer
- Topbar: những control *cần* (shop đang xem, tìm kiếm/⌘K, thông báo lỗi sync/inbox, user). Bỏ control cho có (language nếu chưa i18n thật thì khỏi)
- Không bắt chước header 5 control chen chúc

Command palette: tìm trang + SKU + listing + order + shop. Overlay gọn.

Thông báo: chỉ việc phải làm (listing failed, shop reconnect, chat chưa đọc). Không feed rác.

## 3. Visual — original, một hệ

Viết lại CSS. Bạn chọn palette; ràng buộc:

- Sans hệ thống/Inter; cấm serif giả cổ
- 1 accent, nền xám rất nhạt, card trắng, border hơn shadow
- Số KPI lớn, label nhỏ; trend chỉ khi có so sánh thật
- List/table dễ scan (đơn, listing, chat)
- Login: logo + 2 field + 1 nút

Xóa `App.css` / asset Vite không dùng.

## 4. Dashboard — tự chọn widget theo 5 việc lớn

Đừng lắp 1:1 “xu hướng + recent + profit + theo kênh + pipeline + ranking + về trang này”.

Gợi ý (bạn cắt/ghép, tối đa ~4 khối dưới KPI):

- **Orders:** đơn kỳ này, đơn chờ xử lý, vài đơn mới → `/orders`
- **Listing:** active / failed / vừa sync → `/listings`
- **Finance:** doanh thu, AOV, net **Estimated** nếu `profitEstimated` (thiếu fee/COGS thì nói thẳng)
- **Chat:** unread + 1 CTA inbox
- Filter kỳ 7/30/90 và shop trên URL

Empty/skeleton/error có CTA thật (`Kết nối cửa hàng`, `Mở đơn`). Không chart trống 14 cột 0.

API: `GET /api/dashboard/summary`. Field mới: netProfit, profitEstimated, missingCogsLines, pipeline, listingActivity, shopBreakdown, alerts, recentOrders, orderTrend… Dùng cái **có ích**; không vẽ hết cho đủ spec.

## 5. Trang chức năng

Cùng hệ, không đổi business:

- Login, Orders, Listings + detail, Chat/Inbox, Products + detail, Cửa hàng, Settings
- Finance: đọc summary, giải thích Estimated, link điền cost — không invent Finances API

## 6. Xong thì

```bash
cd frontend && npm run build && npm run lint
```

Error lint = 0. Field JSON cũ vẫn còn.

README 5 dòng: sidebar mới, không còn Flash Deal, mở `http://127.0.0.1:5173`.

Thứ tự: IA + xóa marketing routes → CSS + layout → dashboard (tối ưu, không copy) → pages → palette/notif → build.

Bắt đầu code. Khi xong liệt kê file.

# PROMPT KẾT THÚC
