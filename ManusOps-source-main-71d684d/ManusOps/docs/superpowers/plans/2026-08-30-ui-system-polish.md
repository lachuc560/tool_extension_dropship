# UI System Polish Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Implement the approved readable, consistent Ant Design-backed UI system across the existing e-commerce dashboard without changing product behavior.

**Architecture:** Add a single application-level Ant theme provider and reusable `AppSelect`, `SourceIdentity` and `MetricCard` components. Migrate view code to these primitives while retaining existing handler logic, then centralize typography, spacing, semantic colors and component states in the existing token and global CSS layers.

**Tech Stack:** React 19, TypeScript 6, Vite 8, Ant Design 6, Vitest, Testing Library, native CSS tokens, Plus Jakarta Sans, Phosphor Icons.

**Spec:** `docs/superpowers/specs/2026-08-30-ui-system-polish-design.md`

## Global Constraints

- Keep all routes, API contracts, permissions, business logic and data flow unchanged.
- Use H1 24px, H2 20px, body 16px, compact UI 14px and metadata 12px.
- Use `#182033` as light-theme primary text and preserve accessible dark-theme equivalents.
- Render all application dropdowns through Ant Design Select.
- Keep layout structure and responsive behavior stable.
- Preserve all unrelated dirty-worktree changes.

---

### Task 1: Test harness and design-system contracts

**Files:**
- Modify: `frontend/package.json`
- Modify: `frontend/package-lock.json`
- Modify: `frontend/vite.config.ts`
- Create: `frontend/src/test/setup.ts`
- Create: `frontend/src/components/AppSelect.test.tsx`
- Create: `frontend/src/components/SourceIdentity.test.tsx`
- Create: `frontend/src/components/MetricCard.test.tsx`
- Create: `frontend/src/components/DesignSystemProvider.test.ts`

**Interfaces:**
- Produces: executable `npm test` script and failing contracts for `AppSelect`, `SourceIdentity`, `MetricCard` and `createAppThemeConfig`.

- [ ] Install `antd@6.6.2`, Vitest, jsdom and Testing Library dependencies.
- [ ] Add `test: "vitest run"` and jsdom setup to Vite.
- [ ] Write a failing test proving `AppSelect` exposes labels and forwards selected values through the compatibility change event.
- [ ] Run `npm test -- AppSelect.test.tsx` and confirm failure because `AppSelect` does not exist.
- [ ] Write failing tests proving source badges expose full platform names and metric cards expose semantic labels and metrics.
- [ ] Run the targeted tests and confirm expected missing-module failures.

### Task 2: Theme provider and typography tokens

**Files:**
- Create: `frontend/src/components/DesignSystemProvider.tsx`
- Modify: `frontend/src/main.tsx`
- Modify: `frontend/src/tokens.css`
- Modify: `frontend/src/index.css`
- Test: `frontend/src/components/DesignSystemProvider.test.ts`

**Interfaces:**
- Produces: `createAppThemeConfig(theme: Theme): ThemeConfig` and `DesignSystemProvider({ children })`.
- Consumes: existing `Theme` and the `data-theme` attribute managed by `frontend/src/lib/theme.ts`.

- [ ] Implement `createAppThemeConfig` with the approved text, height, radius, font and semantic tokens.
- [ ] Implement `DesignSystemProvider` with light/dark Ant algorithms and observation of the existing theme attribute.
- [ ] Wrap the application provider tree in `DesignSystemProvider`.
- [ ] Update global type tokens and heading/body rules to the approved scale.
- [ ] Run the provider test and production TypeScript build.

### Task 3: AppSelect and native select migration

**Files:**
- Create: `frontend/src/components/AppSelect.tsx`
- Modify: `frontend/src/index.css`
- Modify: `frontend/src/features/tasks/tasks.css`
- Modify: `frontend/src/components/AlertRuleEditor.tsx`
- Modify: `frontend/src/components/AppLayout.tsx`
- Modify: `frontend/src/components/BulkPushPanel.tsx`
- Modify: `frontend/src/components/TableShell.tsx`
- Modify: `frontend/src/features/tasks/TaskComposer.tsx`
- Modify: `frontend/src/features/tasks/TaskDetailDrawer.tsx`
- Modify: `frontend/src/pages/AuditLogsPage.tsx`
- Modify: `frontend/src/pages/CatalogHubPage.tsx`
- Modify: `frontend/src/pages/EbayAccountsPage.tsx`
- Modify: `frontend/src/pages/FinancePage.tsx`
- Modify: `frontend/src/pages/InboxPage.tsx`
- Modify: `frontend/src/pages/ListingsPage.tsx`
- Modify: `frontend/src/pages/MyWorkPage.tsx`
- Modify: `frontend/src/pages/NotificationsPage.tsx`
- Modify: `frontend/src/pages/OrderDetailPage.tsx`
- Modify: `frontend/src/pages/OrdersPage.tsx`
- Modify: `frontend/src/pages/ProductDetailPage.tsx`
- Modify: `frontend/src/pages/ProductsPage.tsx`
- Modify: `frontend/src/pages/SettingsPage.tsx`
- Modify: `frontend/src/pages/SourceProductsPage.tsx`
- Modify: `frontend/src/pages/TemplatesPage.tsx`
- Modify: `frontend/src/pages/UsersPage.tsx`
- Test: `frontend/src/components/AppSelect.test.tsx`

**Interfaces:**
- Produces: `AppSelect` with native-option compatibility, `options`, `showSearch`, `compact`, `fullWidth`, `aria-label`, `value`, `defaultValue` and existing change-event compatibility.

- [ ] Implement recursive option-child normalization and the compatibility event.
- [ ] Render Ant `Select` with search enabled automatically for lists longer than eight items.
- [ ] Run the AppSelect test and confirm it passes.
- [ ] Replace all 56 native select tags with `AppSelect` while retaining existing handlers and option values.
- [ ] Replace native-select CSS selectors with `.app-select` and Ant semantic selectors.
- [ ] Run `rg -n '<select' frontend/src -g '*.tsx'` and require zero matches.
- [ ] Run tests, lint and build.

### Task 4: Platform source identity

**Files:**
- Modify: `frontend/src/components/SourceIdentity.tsx`
- Modify: `frontend/src/lib/catalog.ts`
- Modify: `frontend/src/tokens.css`
- Modify: `frontend/src/index.css`
- Test: `frontend/src/components/SourceIdentity.test.tsx`

**Interfaces:**
- Produces: accessible source badge markup and a deterministic source-presentation map for Amazon, AliExpress, Walmart, eBay, Etsy and currently supported fallback sources.

- [ ] Implement brand presentation data with full names, accents and Phosphor icon fallbacks.
- [ ] Replace the generic swatch with a small icon/brand mark and retain the full visible platform name.
- [ ] Add restrained light/dark source tints and borders through tokens.
- [ ] Run source tests and verify crawler/catalog pages compile.

### Task 5: Reusable KPI metric cards

**Files:**
- Create: `frontend/src/components/MetricCard.tsx`
- Modify: `frontend/src/pages/CatalogHubPage.tsx`
- Modify: `frontend/src/pages/CrawlerPage.tsx`
- Modify: `frontend/src/index.css`
- Test: `frontend/src/components/MetricCard.test.tsx`

**Interfaces:**
- Produces: `MetricCard({ label, value, helper, icon, tone, trend })` with semantic tones and optional real trend.

- [ ] Implement the minimum component needed by the failing metric-card test.
- [ ] Run the test and confirm green.
- [ ] Migrate dashboard and crawler summary metrics without changing values or data sources.
- [ ] Add semantic information, success, warning, danger and performance styling with subtle tints.
- [ ] Verify metric values remain tabular and readable at narrow widths.

### Task 6: System-wide consistency and accessibility audit

**Files:**
- Modify: `frontend/src/tokens.css`
- Modify: `frontend/src/index.css`
- Modify: `frontend/src/features/tasks/tasks.css`
- Modify: affected page/component CSS selectors discovered during audit.

**Interfaces:**
- Consumes: all design primitives from Tasks 2-5.
- Produces: consistent 4px/8px spacing, control heights, card radii, visible focus and reduced-motion behavior.

- [ ] Update sidebar hover underline and stronger active state.
- [ ] Replace primary-content font sizes below 14px; retain 12px only for helper/metadata text.
- [ ] Standardize input, button and select heights and radii.
- [ ] Add reduced-motion fallbacks for hover/underline transitions.
- [ ] Audit light/dark text, borders, cards, forms and tables for contrast and hierarchy.

### Task 7: Verification, packaging and release handoff

**Files:**
- Modify only if verification reveals a concrete regression.
- Review: `docs/DEPLOY-SERVER.md`
- Review: `scripts/package-server-release.sh`

**Interfaces:**
- Produces: a verified frontend build, release package and concise change report.

- [ ] Run `npm test` in `frontend` and require zero failures.
- [ ] Run `npm run lint` in `frontend` and require exit 0.
- [ ] Run `npm run build` in `frontend` and require exit 0.
- [ ] Run existing backend tests to prove UI work did not disturb server behavior.
- [ ] Test representative screens at 375px, 768px, 1024px and 1440px in the browser, including dark mode and keyboard focus.
- [ ] Package with the existing release script and deploy through the documented VPS process if the current credentials and server remain reachable.
- [ ] Report changed components, tokens, native-to-Ant replacements, source/KPI redesign and modified files.

