# Manus Hub UI V7 handoff

## Delivery

- Branch: `ui-v7-codex`
- Frontend: React, TypeScript, Vite, TanStack Query, custom semantic CSS
- Visual direction: dense enterprise e-commerce operations console with a single blue accent, cool neutral surfaces, Plus Jakarta Sans, Phosphor icons, and full light/dark themes
- Existing route URLs, API contracts, query keys, business calculations, and backend behavior remain unchanged

## What changed

### Application shell

- Grouped navigation for Workdesk, Operations, Catalog, Tools, Money, and Organization
- POD Studio and DS Ops workspace switcher
- API-sourced Sandbox or Production ribbon
- Global command palette for pages, orders, products, buyers, and stores
- Store scope, alert drawer, account menu, persistent theme, and mobile navigation

### Operational pages

- Redesigned Dashboard, Orders, Messages, Source Items, Products, Listings, Templates, Stores, Members, Teams, and Settings
- Redesigned finance workspaces for Settlement, P&L, COGS, and Balance & Payouts
- Dense sortable tables, sticky actions, filter chips, queue tabs, bulk action bars, drawers, dialogs, contextual empty states, and skeleton states
- Separate marketplace status, internal pipeline, SLA, payout, settlement, and estimated finance treatments

### Responsive and accessibility behavior

- Desktop, tablet, and 375px mobile layouts
- Off-canvas navigation and internally scrollable tables on small screens
- Visible keyboard focus, semantic table headers, `aria-sort`, accessible names for icon buttons, Escape dismissal, reduced-motion support, and color-independent status labels

## Role behavior

| Role | Experience |
| --- | --- |
| SystemAdmin | Full operations, finance, stores, teams, members, settings, and API key controls |
| TeamAdmin | Team-scoped operations and finance with account administration where already permitted |
| Employee | Assigned-store operations without finance navigation, money KPIs, order totals, prices, costs, revenue, or profit surfaces |
| Accountant | Finance plus read-only operational context; publishing, processing, assignment, message sending, catalog mutation, and other operational controls are removed |

These frontend affordances complement the existing backend authorization. The backend remains the source of truth.

## Verification

The following production gates pass:

```text
npx tsc -b
npx oxlint src
npm run build
```

A signed-in browser sweep covered all main routes from Dashboard through Settings with no fatal application state or page-level horizontal overflow. Light and dark themes were checked on Dashboard, Orders, Messages, and Finance. The mobile shell, login, navigation, and Orders workspace were checked at 375 x 812.

The local seed database contains no real orders. The Orders empty state is verified, but a populated order-detail screen was not fabricated or visually approved. Exercise that screen once a real or sanctioned test order is available.

## QA references

- `docs/screenshots/ui-v7/dashboard-light.jpg`
- `docs/screenshots/ui-v7/dashboard-dark.jpg`
- `docs/screenshots/ui-v7/orders-light.jpg`
- `docs/screenshots/ui-v7/orders-dark.jpg`
- `docs/screenshots/ui-v7/messages-light.jpg`
- `docs/screenshots/ui-v7/messages-dark.jpg`
- `docs/screenshots/ui-v7/finance-light.jpg`
- `docs/screenshots/ui-v7/finance-dark.jpg`
- `docs/screenshots/ui-v7/orders-mobile.jpg`
- `docs/screenshots/ui-v7/mobile-nav-dark.jpg`
- `docs/screenshots/ui-v7/login-light.jpg`
- `docs/screenshots/ui-v7/login-mobile.jpg`
- `docs/screenshots/ui-v7/command-palette-dark.jpg`

## Recommended continuation for AI Code

1. Connect a sanctioned dataset and run a second visual pass on populated tables, order detail, listing detail, product detail, and long message threads.
2. Run end-to-end role checks with one account per role, including direct-route attempts and backend-denied mutations.
3. Add route-level code splitting if the current single JavaScript chunk warning matters for the target deployment.
4. Add Playwright regression tests for the shell, command palette, mobile navigation, key empty states, and role-sensitive controls.
5. Preserve semantic tokens and shared components in `tokens.css`, `index.css`, `AppLayout`, `TableShell`, and `Icon` when extending the interface.
