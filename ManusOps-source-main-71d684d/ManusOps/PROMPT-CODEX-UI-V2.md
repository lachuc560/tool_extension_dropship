# MASTER PROMPT — Rebuild toàn bộ UI/UX (đưa cho Codex)

> **Cách dùng (cho chủ dự án):** copy từ `=== PROMPT START ===` đến `=== PROMPT END ===` và dán vào Codex,
> chạy trong thư mục `~/Desktop/Ebay-Manager-Grok`. Codex làm xong trên branch `ui-v7-codex` thì quay lại
> đưa cho phiên AI để review + tích hợp. File này thay thế `PROMPT-CODEX-UI.md` (đã lỗi thời).

---

=== PROMPT START ===

# Mission

You are a **principal product designer + senior frontend engineer**. Rebuild the entire UI/UX of an
existing, working eBay operations app **from scratch** — new information architecture, new layouts, new
visual language, new component system. The backend, the API contract, and the feature set are **frozen**:
you are redesigning how the product looks, is organized, and feels — not what it does.

The owner rejected two previous incremental redesigns as "still the old UI." Do **not** restyle what
exists. Start from a blank canvas: design the app you would ship if this were a $50M ARR SaaS, then
implement it against the existing API.

Work on branch **`ui-v7-codex`**. Never commit to `main`.

---

# 1. Product context

**Manus Hub (eBay Manager)** — an internal operations console for a Vietnamese e-commerce team running
two businesses on eBay from one app:

- **POD Studio** — print-on-demand (2D/3D t-shirts, posters): crawl design/product sources → convert to
  internal products → apply listing templates → create eBay listing drafts → a human clicks publish.
- **DS Ops** — dropshipping (AliExpress/Amazon/Walmart/Zoro sources): crawl → convert → AI SEO
  title/description (human approves) → draft → human publishes.

Shared across both: eBay OAuth store connections, order sync + manual fulfillment pipeline, buyer
messaging (12h reply SLA), finance (settlements, payouts, P&L, COGS), team/RBAC.

Users: a small operations team. Roles: **SystemAdmin** (sees everything), **TeamAdmin** (their team),
**Employee** (only assigned stores; NO finance access), **Accountant** (finance + read, no operations).

Production runs at manusops.com with a live eBay store connected. **All UI text must be English** for
now (Vietnamese localization happens later — so keep all user-facing strings easy to find, and use fonts
with full Vietnamese glyph support).

---

# 2. Repo facts (read before designing)

- Workspace: `~/Desktop/Ebay-Manager-Grok`. Frontend: `frontend/` — React 19 + TypeScript + Vite +
  TanStack Query + React Router. Backend: `src/EbayManager.Api` (.NET) — **do not modify anything
  outside `frontend/`** except adding an optional note to docs.
- API client: `frontend/src/api/client.ts` (`apiFetch`, JWT in localStorage `ebay_manager_token`).
- All DTO shapes: `frontend/src/types.ts`. **Read this file first** — never invent fields.
- Current pages live in `frontend/src/pages/`, shared logic in `frontend/src/lib/` (SLA math, status
  label maps, CSV export). Reuse the **logic**, replace the **presentation**.
- Run locally:
  ```bash
  ./scripts/dev-up.sh                                   # Postgres + Redis (Docker)
  export PATH="/opt/homebrew/opt/dotnet/bin:$PATH"; export DOTNET_ROOT="/opt/homebrew/opt/dotnet/libexec"
  dotnet run --project src/EbayManager.Api              # API :5080
  cd frontend && npm run dev                            # UI :5173
  ```
  Login with `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` from `.env`.
- Verify gates (must pass before every commit): `cd frontend && npx tsc -b && npx oxlint src && npm run build`.

## API surface (frozen — the UI consumes exactly this)

```
POST /api/auth/login · GET /api/auth/me · GET /api/config        (env: Sandbox|Production)
GET  /api/dashboard/summary?days&shopId&userId                   (KPIs, deltas, dailySeries, pipeline,
                                                                  staffRanking, recentOrders, listingActivity, alerts)
GET  /api/source-products?channel=&source=  GET /api/source-products/{id}  POST .../{id}/convert
GET/PUT /api/products/{id} · GET /api/products?channel=&status=
POST /api/products/{id}/ai/seo|description|aspects · POST /api/products/{id}/apply-template
POST /api/products/bulk-price · POST /api/products/bulk-text · GET/PUT /api/products/{id}/variants
GET/POST /api/products/{id}/cogs
GET/POST /api/listing-templates?channel=&includeInactive= · GET/PUT /api/listing-templates/{id}
GET /api/listings?channel=&status= · POST /api/listings · POST /api/listings/bulk
POST /api/listings/{id}/publish|retry|revise|end
GET /api/orders?ebayAccountId=&status=&search= · GET /api/orders/{id} · GET /api/orders/{id}/timeline
PUT /api/orders/{id}/pipeline · PUT /api/orders/{id}/assignee
GET /api/inbox · GET /api/inbox/{id} · POST /api/inbox/{id}/reply|notes · POST /api/inbox/{id}/ai-reply
PUT /api/inbox/{id}/assignee|state · POST /api/inbox/sync · POST /api/inbox/mark-all-read
GET/POST/DELETE /api/macros
GET /api/finance/settlement-summary?days&shopId · GET /api/finance/payouts · POST /api/finance/sync
GET /api/finance/transactions?matchStatus=&shopId= · POST /api/finance/transactions/{id}/match|ignore
GET /api/finance/pnl?days&groupBy=shop|assignee|channel&shopId · GET /api/finance/balance?shopId
GET /api/finance/cogs-coverage?days&shopId
GET/POST/PUT /api/tasks · GET /api/analytics/staff?days=30
GET /api/ebay-accounts · POST /api/ebay-accounts/connect|reconnect|disconnect · PUT .../{id}/assignments
PUT /api/ebay-accounts/{id}/display-name · GET /api/ebay-accounts/{id}/listing-setup?marketplaceId=
GET/POST/PUT /api/users · GET/POST/PUT /api/teams · GET/POST /api/api-keys · POST .../{id}/revoke
```

Realtime: SignalR hub `/hubs/app` emits `listingUpdated` / `orderUpdated` / `inboxUpdated` — current
code invalidates TanStack Query caches (`frontend/src/realtime/useRealtime.ts`). Keep that wiring.

---

# 3. Non-negotiable product rules (violating any = failed delivery)

1. **No fabricated numbers.** A metric without a real source renders as "not available yet" / "·" plus
   an explanation — never a fake value, never sample/demo data baked into the UI.
2. **Estimated ≠ actual.** Profit or fees computed from incomplete data always carry an explicit
   "Estimated" treatment (the current app uses amber). Settled/real money may be visually distinct.
3. **Nothing auto-publishes.** The app creates listing *drafts*; a human clicks Publish/Revise/End.
   Copy must never imply automation of publishing or supplier ordering.
4. **Two-tier order status.** Primary status = the *marketplace* status derived in
   `frontend/src/lib/orders.ts → marketplaceStatus()` (cancelled > refunded > shipped/delivered-est).
   Secondary = the *internal* 8-step pipeline (Unprocessed → Queued → SentToSupplier → InProduction →
   Shipped → Completed / Failed / Cancelled) that the team moves manually. Never merge the two.
   Note: eBay never confirms real delivery via API — "Delivered (est. …)" is an estimate label.
5. **Per-order money vs payout.** `order.settlement.saleNet` is that order's real net; `payoutAmount`
   is a whole batch of many orders. Never present a payout as one order's money. REFUND amounts are
   stored **negative** — compare with `!== 0`, display with `Math.abs`.
6. **RBAC is real.** Employee: no finance data anywhere (don't even fetch it). Accountant: no
   operational mutations. The backend enforces; the UI must not tease locked features.
7. **Environment ribbon.** A thin always-visible banner: red-ish for Production ("live data — orders
   and money are real"), amber for Sandbox. Text comes from `GET /api/config` via
   `frontend/src/lib/appConfig.ts`. Never hardcode the environment.
8. **Secrets never render.** OAuth tokens/passwords never appear; extension API keys show once at
   creation, then prefix-only.
9. **SLA logic stays.** Ship-by countdown (off once marketplace closed the order) and 12h reply SLA
   for buyer messages — reuse `lib/orders.ts` / existing inbox SLA math.
10. **Routes are frozen** (deep links + the Chrome extension depend on them): `/login`, `/orders`,
    `/orders/:id`, `/inbox`, `/my-work`, `/finance`, `/finance/pnl|cogs|payouts`, `/ebay-accounts`,
    `/users`, `/teams`, `/settings`, and per-workspace `/pod|/dropship` + `/source-products(/:id)`,
    `/products(/:id)`, `/listings(/:id)`, `/templates` (POD only), `/crawler`, `/ai`. You may add
    redirects and reorganize *navigation*, but existing URLs must keep working.

---

# 4. What you are free to do (this is the point)

- **Invent the IA.** Group, name, and order the navigation however serves the daily loop best
  (process orders → answer buyers → publish listings → watch money). You are NOT bound by the current
  sidebar, the current page compositions, or any previous design pass (v5/v6) in git history.
- **Replace the entire component system.** Delete/rewrite `frontend/src/index.css`, `tokens.css`, and
  any presentational component. Keep or rewrite utility components (`TableShell`, `FilterChip`,
  `RowMenu`, `InfoPanel`, `Toast`, `CommandPalette`) — your choice, but their *capabilities* must
  survive (see §5).
- **Styling stack:** vanilla CSS (variables) or **Tailwind CSS v4** — your choice. No runtime
  CSS-in-JS, no component libraries that fight the design (no MUI/AntD). Headless libraries
  (Radix primitives, cmdk) are allowed. Charts: hand-rolled SVG or one lightweight lib.
- **Fonts:** any Google Fonts **with a Vietnamese subset** (the UI will be localized later) and real
  tabular figures for money columns. Verify tabular alignment, don't assume.
- **Workspace switching** (POD vs Dropship) can be reinvented (dropdown, tabs, split nav…) as long as
  both workspaces and the shared sections stay one app.

---

# 5. Capability checklist per screen (feature parity — every box must exist somewhere in your design)

**Shell** — workspace switcher (POD/DS), global search / command palette (⌘K) over pages+stores+SKUs+
orders+buyers, store scope filter, notifications (dashboard `alerts`), theme toggle (light/dark,
`<html data-theme="dark">`, localStorage `em.theme`), user menu, env ribbon, mobile nav.

**Dashboard** (`/pod`, `/dropship`) — period 7/30/90d; KPIs revenue/orders/AOV/profit with real
previous-period deltas (hide delta when API returns null — no fake 0%); estimated-profit warning with
missing-COGS count; pipeline funnel (snapshots→product drafts→publish→fulfill) with click-through;
revenue+profit and orders/day charts from `dailySeries`; recent orders; internal pipeline breakdown;
listing activity; staff ranking (hidden from Employee); source breakdown.

**Orders** — tabs/queues by SLA + pipeline (overdue, due today, unprocessed, processing, shipped,
completed, closed, all) with counts; search; multi-select filters (store, internal status, SLA,
assignee); saved views (localStorage); column show/hide (localStorage); result count + sum; bulk
assign / bulk pipeline move / CSV export (client-side, existing `lib/orders.ts` + `lib/csv.ts`);
rows: thumbnail, order#, buyer, title, SKU, store, ZIP, tracking link (carrier URL via
`lib/format.ts → trackingUrl`), qty, money columns (total/subtotal/discount/buyer-shipping/fee/net),
marketplace-status pill + internal pipeline, ship-by SLA, assignee, date; row menu (open, quick view,
copy ID); quick-view drawer with pipeline/assignee editing.

**Order detail** — progress (ordered→shipped→payout), hold-reason banner, line items with tracking,
order finances (each figure labeled with its source: settled/estimated/COGS-ledger/none), settlement
& payout panel (buyer paid, actual fee, net "you receive", refund, payout id/date), SLA panel,
manual pipeline + note (goes to timeline) + assignee, audit timeline, buyer panel.

**Messages** (`/inbox`) — two inboxes: Buyers (actionable, SLA) vs From eBay (read-only system mail,
collapsed email cards with expand); queues: awaiting reply / mine / unread / waiting / done / all;
store filter; search; mark-all-read; manual sync; thread: state + assignee controls, SLA chip,
bubbles with sender name, internal notes (visually distinct, never sent), AI draft (fills composer,
human edits + sends), reply templates (macros CRUD, `{buyer_name} {order_id} {item_id} {store}`
variable substitution); buyer context panel: latest order card (thumbnail, total, pipeline, tracking,
ZIP) + other orders.

**Finance** (Accountant/Admin only) — 4 sections: **Settlement** (KPIs, pending-balance table
available/processing/hold per store, unmatched transactions with manual match-to-order + ignore,
payouts list), **P&L** (group by store/staff/channel; coverage banner "numbers are higher than
reality — X% have COGS, Y% settled fees" linking to COGS; totals strip; formula footnote),
**COGS** (coverage stats, SKUs missing cost sorted by revenue with inline "record cost" —
effective-dated ledger, note that past months don't change), **Balance & Payouts** (marketplace
balance equation total=available+processing+hold per eBay, paid-out totals, orders with holds).
CSV export on every table.

**Stores** (`/ebay-accounts`) — connect flow: pick team → generate one-time OAuth URL (10-min expiry,
open or copy — the owner authorizes in a browser that's logged into the store); table: display-name
inline rename (internal alias, keeps eBay name as subtitle), status incl. needs-reconnect, balances
(finance roles only), listing count, orders 30d, token expiry with <7-day warning, last sync,
assigned staff, deep-link to that store's Messages; row actions: rename / reconnect / assign staff
(team employees multi-select) / disconnect (confirm). Unassigned-stores warning banner.

**Source Items** — POD sources: Etsy, Amazon, eBay, Website(Shopify/Woo); DS sources: AliExpress,
Amazon, Walmart, Zoro, Staples, eBay (single source of truth:
`frontend/src/lib/catalog.ts` — show only the active workspace's sources). Snapshot list (grid or
table — your call) with source badge, converted/not-converted, POD kind filter, convert→product
action, snapshot detail page (images, raw data, convert).

**Products** — status tabs (draft/ready/archived), POD-kind filter, search; table with thumbnail,
SKU, price + cost (missing cost flagged), qty, status, edited-flag, template (POD); bulk: price ±%/±$
/set, find&replace with preview, apply POD template, push drafts to multiple stores
(`BulkPushPanel`); product detail: edit fields, images, item specifics, variants matrix
(size×color, internal only — NOT pushed to eBay; don't imply it is), COGS ledger entries, AI
SEO/description (suggestion → human saves), create-listing shortcut.

**Templates** (POD only) — pattern editor (`{{title}} {{kind}} {{sku}} {{description}}`), POD kind,
default category, default item specifics, active toggle; list with products-using count.
NOTE for JSX: write `{'{{title}}'}` to render literal braces.

**Listings** — status tabs with counts (draft/queued/publishing/published/failed/ended), store filter,
search; create-draft form (product, store, category ID, and location/policies fetched from
`listing-setup` per store — handle stores with zero business policies with a helpful error); retry
failed (single + all); publish/retry per row; listing detail (error history, publish/revise/end).
Only listings created by this app are tracked — say so in an empty-state/info, don't fake imports.

**Crawler** — setup/instruction page for the Chrome extension (API key from Settings, pick workspace,
open product page, import) + snapshot counts by source. POD note: extension currently only extracts
Amazon for POD; other POD sources are backend-valid but the extension adds them later.

**AI Studio** — honest queue view: products not yet edited (DS) / not yet templated (POD) with
links to act. Zero server queues — never render a fake "3 jobs running".

**My Tasks** — personal queue: open tasks (create with deadline, mark done), orders assigned to me
(not finished, sorted by ship-by), chats assigned to me — each with SLA chips.

**Members/Teams/Settings** — members table (role editor, activate/deactivate, assigned-store count,
last active), role legend (4 roles, what each can/can't), create member (min-10-char password, never
re-shown); teams CRUD (SystemAdmin); settings: profile, environment card, extension API keys
(create → shown once → revoke, last-used).

**Login** — env ribbon, brand, email/password, error state, no secrets hints beyond ".env on this machine".

**System states everywhere** — every data view designs: loading (skeletons, not spinners-only),
empty (explains why + CTA), error (actionable message), and filtered-to-zero as distinct states.

---

# 6. Design quality bar

Aim: the calm, dense-but-breathing precision of Linear / Stripe Dashboard / Attio — not their clone,
their *level*. Specifics that will be checked:

- One accent color used with intent; full light **and** dark themes via CSS variables (`data-theme`),
  every color token defined in both; body background explicit.
- Typographic hierarchy with a display face + UI face (Vietnamese-capable), `tabular-nums` on all
  money/qty columns, no more than 5 text sizes per screen.
- Data tables: sticky header, sortable columns, client pagination with page-size, hover states,
  row actions that don't shift layout, horizontal scroll inside the table container (never the page),
  sticky action column where columns overflow, empty cells as a muted "·" (never blank, never "N/A").
- Motion: subtle, physical (custom cubic-bezier), 120–400ms, transform/opacity only; entrance
  animations must not break `position: fixed` children (portal popovers to `document.body` — the old
  code learned this the hard way).
- Responsive to 375px: nav collapses, tables adapt (scroll or card-ify), controls stay reachable.
- Accessibility: visible focus rings, aria-labels on icon buttons, aria-sort on sortable headers,
  Escape closes overlays, forms keyboard-completable.
- No AI-slop tells: no purple-gradient-on-everything, no three-equal-cards hero, no emoji-as-icons
  system (a coherent icon set), no lorem ipsum, no fake avatars/testimonials, no "Welcome back 👋".

---

# 7. Engineering constraints

- TypeScript strict; `npx tsc -b`, `npx oxlint src`, `npm run build` all clean before each commit.
- Keep TanStack Query for data (reuse existing query keys where practical — realtime invalidation
  depends on prefixes `orders`, `inbox`, `listings`, `dashboard`, `finance`).
- Keep `api/client.ts` and `types.ts` as the data layer (extend types only for missing optional
  fields that the API actually returns — check the .NET DTOs in `src/EbayManager.Api/Features/**`
  if unsure; do not modify backend).
- Keep `lib/orders.ts` business math (SLA, marketplaceStatus, CSV) — restyle labels/classes freely.
- localStorage keys you may reuse or rename (migrate gracefully): `em.theme`, `em.workspace`,
  `em.orders.views`, `em.orders.columns.v3`, `ebay_manager_token`.
- All copy in English, sentence case, concise, no exclamation marks, no "Oops".
- Commit in coherent steps with clear messages (English or Vietnamese fine), all on `ui-v7-codex`.

---

# 8. Working method & deliverables

1. **Explore first**: run the app, click every page with the seed login, read `types.ts`,
   `lib/orders.ts`, `lib/catalog.ts`, and skim each page in `frontend/src/pages/` for behaviors
   (they are the feature-parity spec; §5 is the summary).
2. **Write your design brief** to `docs/UI-V7-DESIGN.md` *before* coding: chosen IA (nav tree),
   layout system, tokens (type scale, spacing, radii, color), component inventory, and 3–5 key
   screen wireframes described in text. Commit it first.
3. Build the shell + design system, then screens in priority order:
   Dashboard → Orders (+detail) → Messages → Listings/Products/Sources/Templates → Finance →
   Stores/Members/Settings/My Tasks/Crawler/AI Studio → Login.
4. If real data is needed to judge density, seed the **local** Postgres only, and delete the seed
   afterwards (`docker exec ebay-manager-postgres psql -U ebay -d ebay_manager`). Never touch
   production, never bake sample data into components.
5. **Final report** (in the PR/summary): screens shipped, IA decisions and why, anything from §5 you
   deliberately deferred (with reason), verify-gate output, and screenshots (light + dark) of
   Dashboard, Orders, an order detail, Messages, and Finance.

Definition of done: every route renders the new design with feature parity per §5, both themes,
responsive, gates clean, no Vietnamese strings, no fabricated data anywhere.

=== PROMPT END ===
