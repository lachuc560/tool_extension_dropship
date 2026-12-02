# AI Studio AI1 — title 3 phương án + mô tả (DeepSeek, chọn dịch vụ) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Tab "Tiêu đề & mô tả" và "Cài đặt AI" trong AI Studio: AI (DeepSeek mặc định, đổi được) viết 3 title ≤ 80 ký tự dùng keyword nóng + mô tả HTML sạch; người dùng sửa và bấm "Dùng" mới lưu.

**Architecture:** Dịch vụ AI chọn trong bảng `AiStudioSettings`; `DbAiTextTargets` (scoped) đọc lựa chọn + khóa từ `.env` → `HttpAiTextClient` (mọi chỗ dùng AI) gọi đúng dịch vụ. `AiStudioService` dựng ngữ cảnh (sản phẩm, sản phẩm nguồn, keyword nóng khớp), gọi `IAiTextClient.CompleteJsonAsync`, kiểm / làm sạch, lưu đề xuất; mô tả do máy chủ dựng HTML từ cấu trúc JSON (không nhận HTML tự do).

**Tech Stack:** ASP.NET Core 10, EF Core (Npgsql / InMemory test), React 19 + TanStack Query, Vitest.

**Spec:** `docs/superpowers/specs/2026-10-11-ai-studio-design.md` (mục 3, 6, 7, 8, 9 — phần AI1)

## Global Constraints
- AI chỉ đề xuất; chỉ lưu vào sản phẩm khi người dùng bấm "Dùng". Không sửa listing đang chạy.
- Khóa chỉ trong `.env` (`DEEPSEEK_API_KEY`, `OPENAI_API_KEY`, `AI_API_KEY` cho Custom); API không bao giờ trả khóa.
- Title ≤ 80 ký tự, tiếng Anh, không "Amazon / Walmart / AliExpress / dropship", không email / URL / điện thoại.
- Mô tả chỉ dùng thẻ `h3, p, ul, li, table, tr, th, td, strong`; máy chủ escape mọi chữ.
- UI tiếng Việt, đủ 5 trạng thái (od-craft).

---

### Task 1: Chọn dịch vụ AI + hạn mức
**Files:** Create `Entities/AiStudioSettings.cs`, `Integrations/Ai/AiTextTargets.cs`; Modify `Data/AppDbContext.cs`, `Integrations/Ai/HttpAiTextClient.cs`, `Integrations/Ai/AiTextContracts.cs` (+`CompleteJsonAsync`), `HeuristicAiTextClient.cs`, `tests/.../FakeAiTextClient.cs`, `Program.cs`; migration `AddAiStudio`.
- `AiStudioSettings { Id, TextProvider ("DeepSeek"|"OpenAI"|"Custom"), TextModel?, DailyTextLimit = 500, TextCallsDate?, TextCallsToday, UpdatedAt }`.
- `IAiTextTargets.ResolveAsync(ct) → AiTextTarget?(Provider, Endpoint, Model, ApiKey)`; `DbAiTextTargets` (bảng + IConfiguration), `ConfigAiTextTargets` (chỉ AI_* — giữ test cũ).
- `HttpAiTextClient`: constructor 3 tham số giữ nguyên (dùng `ConfigAiTextTargets`), constructor DI `[ActivatorUtilitiesConstructor]` nhận `IAiTextTargets`; mỗi hàm resolve target (null → heuristic như cũ). `CompleteJsonAsync(system, user, temperature, ct)` trả null khi chưa có khóa.
- Test: resolve đúng endpoint / model theo dịch vụ; thiếu khóa → null.

### Task 2: AiStudioService — title, mô tả, dùng
**Files:** Create `Features/AiStudio/{AiStudioService,AiStudioController,AiStudioDtos,AiTitleRules,AiDescriptionBuilder,AiKeywordMatcher}.cs`; Modify `Entities/Product.cs` (+`AiTitleOptionsJson`, `AiDescriptionDraftJson`).
- `POST api/ai-studio/products/{id}/titles` → 3 phương án (title, length, keywordsUsed, keywordsMissing) + keyword nóng; lưu `AiTitleOptionsJson`.
- `POST api/ai-studio/products/{id}/description` → `{intro, features[], package[], specs[] (từ thông số đã có), html}`; lưu `AiDescriptionDraftJson`, `AiSuggestedDescription`.
- `POST api/ai-studio/products/{id}/apply` `{title?, description?: {intro, features, package}}` → ghi Title / Description (HTML máy chủ dựng), `HasUserEdits`, `AiAppliedAt`, `ContentReviewedAt`, audit.
- `GET/PUT api/ai-studio/settings` (PUT: SystemAdmin) → dịch vụ, model, hạn mức, đã dùng hôm nay, khóa đã có theo từng dịch vụ.
- Hạn mức: mỗi lệnh AI +1; vượt → 429 `ai_daily_limit`. Chưa có khóa → 400 `ai_not_configured` kèm lệnh `./scripts/set-ai-key.sh deepseek`.
- Test (FakeAiTextClient trả JSON đặt sẵn): 3 title cắt ≤ 80, bỏ tên Amazon, keyword khớp / thiếu; mô tả escape `<script>`, specs lấy từ thông số; apply ghi đúng; quyền team; hạn mức; thiếu khóa.

### Task 3: scripts/set-ai-key.sh
- `./scripts/set-ai-key.sh deepseek|openai` — hỏi khóa ẩn, chỉ nhận `[A-Za-z0-9._-]`, ghi `DEEPSEEK_API_KEY='…'` / `OPENAI_API_KEY='…'`, kiểm băm qua compose + bash, khởi động lại api.

### Task 4: Giao diện AI Studio (Dropship)
**Files:** Create `frontend/src/pages/AiStudioPage.tsx`, `AiStudioText.tsx`, `AiStudioSettings.tsx`, `AiStudioPage.css`, `AiStudioPage.test.tsx`, `frontend/src/lib/aiStudio.ts`; Modify `App.tsx` (`/dropship/ai` → AiStudioPage; `/pod/ai` giữ AiJobsPage).
- Tab "Tiêu đề & mô tả": danh sách sản phẩm (tìm, lọc chưa chỉnh / đã dùng AI) + khung sản phẩm: title hiện tại, "AI viết 3 title", thẻ phương án (chọn, sửa, đếm ký tự, keyword có / thiếu), "Dùng title này"; "AI viết mô tả" → sửa giới thiệu / tính năng / hộp gồm, xem trước, "Dùng mô tả này".
- Tab "Cài đặt AI": dịch vụ, model, hạn mức, khóa đã có / chưa có (+ lệnh nhập khóa), đã dùng hôm nay.
- Test Vitest: tải / lỗi / trống; viết title → chọn → dùng gọi đúng API; chưa có khóa hiện hướng dẫn.

### Task 5: Ghép, deploy, thử thật
- Review, ghép `main`, deploy; Minsu chạy `./scripts/set-ai-key.sh deepseek`; thử 3 sản phẩm thật.
