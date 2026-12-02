# Manus Hub UI V7 design brief

## Design read

Manus Hub is a high-density internal e-commerce operations console for a small team that works against live marketplace deadlines and financial data. The interface should feel calm, exact, and operational. It borrows the product discipline of Linear, Stripe Dashboard, and Attio without copying their visual signatures.

- Redesign mode: full visual and information architecture overhaul
- Design variance: 4/10. Predictable navigation and tables, with selective asymmetry on dashboards and detail pages.
- Motion intensity: 3/10. Hover, pressed, overlay, and state transitions only.
- Visual density: 8/10. Compact controls, data-forward layouts, and no decorative card grids.
- Primary accent: operations blue. Semantic green, amber, and red remain reserved for real system states.
- Theme: full light and dark themes using semantic CSS variables on `html[data-theme="dark"]`.

## Experience principles

1. **Daily work comes first.** Orders, buyer messages, and assigned work are reachable before catalog administration.
2. **Marketplace truth stays visible.** Marketplace status and internal pipeline are separate. Estimated and settled money never share the same treatment.
3. **Density without noise.** Tables carry operational detail; spacing, typography, and separators create hierarchy instead of nested cards.
4. **Scope is always legible.** The active POD or Dropship workspace and store scope stay visible in the shell.
5. **No dead-end states.** Loading, empty, filtered-empty, and error states explain what happened and what the user can do next.
6. **Human approval is explicit.** AI writes drafts. Manus Hub prepares listing drafts. A person saves, publishes, revises, fulfills, or sends.

## Information architecture

### Global shell

- Workspace control: POD Studio or DS Ops
- Store scope: all assigned stores or one store
- Global command palette: pages, stores, SKUs, orders, and buyers
- Environment ribbon: API-sourced Production or Sandbox state
- Notifications: dashboard alerts only
- Theme and user controls

### Primary navigation

1. **Workdesk**
   - Dashboard
   - My tasks
2. **Operations**
   - Orders
   - Messages
3. **Catalog**
   - Source items
   - Products
   - Listings
   - Templates (POD only)
4. **Tools**
   - Crawler
   - AI Studio
5. **Money**
   - Settlement
   - P&L
   - COGS
   - Balance and payouts
6. **Organization**
   - Stores
   - Members
   - Teams (SystemAdmin)
   - Settings

Finance navigation and queries are absent for Employee users. Operational mutations are absent for Accountant users.

## Layout system

- Desktop shell: 248px sidebar, 44px environment ribbon, 56px command bar, fluid content canvas.
- Content width: fluid up to 1680px so operational tables can use large displays.
- Page header: title and one-line purpose on the left; primary filters and actions on the right.
- Dashboard: 12-column grid. KPI strip is flat and divided, not a row of floating cards.
- List pages: queue tabs, filter toolbar, bulk action strip, then one table surface.
- Detail pages: 8/4 desktop grid. Main workflow and records on the left, status and actions on the right.
- Mobile under 768px: off-canvas navigation, scrollable queue tabs, stacked toolbars, horizontal table scroll, and single-column detail layouts.

## Tokens

### Typography

- Display: Plus Jakarta Sans Variable, 650-750 weight, compact tracking.
- UI: system sans stack with full Vietnamese glyph support.
- Numeric: tabular figures enabled for money, quantities, dates, IDs, and chart axes.
- Screen type sizes: 12, 13, 14, 18, and 28px. Detail records may use 22px for primary financial values.

### Spacing

- Base unit: 4px.
- Control heights: 32px compact, 36px standard, 40px primary.
- Page padding: 16px mobile, 24px tablet, 32px desktop.
- Section gaps: 16 or 24px. Table cell padding: 10px vertical, 12px horizontal.

### Shape

- Inputs and buttons: 8px radius.
- Panels, drawers, and dialogs: 12px radius.
- Tags and status chips: full pill only when they represent compact state or filters.
- Tables and metric strips use separators and negative space instead of independent rounded cards.

### Color

- Accent: `#2f63d7` light, `#79a7ff` dark.
- Light canvas: cool neutral gray with white working surfaces.
- Dark canvas: blue-charcoal with lifted neutral surfaces.
- Success, warning, and danger are semantic tokens and never decorative accents.
- Estimated finance uses amber and the word "Estimated". Settled finance uses neutral or success treatment with a source label.

### Layering

- Base content: 0
- Sticky table and command headers: 10
- Sidebar mobile backdrop: 30
- Popovers and row menus: 50
- Drawers: 70
- Dialogs and command palette: 90
- Toasts: 110

## Component inventory

- `AppLayout`: environment ribbon, workspace switcher, grouped navigation, command bar, store scope, alerts, account menu, and mobile navigation.
- `PageHeader`: title, concise purpose, optional guide, filters, and actions.
- `MetricStrip`: source-aware values, optional real delta, and estimated labels.
- `QueueTabs`: counts and URL/local state integration.
- `FilterChip`: multi-select portal popover with keyboard and Escape behavior.
- `TableShell`: sticky sortable header, internal horizontal scrolling, sticky action column, pagination, mobile-safe controls, and four data states.
- `StatusBadge`: marketplace, internal pipeline, finance source, store, and sync variants.
- `InfoPanel`: contextual help drawer.
- `QuickViewDrawer`: order edits without leaving the queue.
- `CommandPalette`: grouped search results and keyboard navigation.
- `Toast`: polite status feedback with success or error icon.
- `EmptyState`, `ErrorState`, and `Skeleton`: content-shaped system states.

## Key screen wireframes

### Dashboard

```
[Dashboard title]                         [7d 30d 90d] [Store] [Staff]
[Revenue | Orders | AOV | Est. profit] flat divided metric strip
[Revenue and profit chart             ][Pipeline funnel / blockers]
[Recent orders table                   ][Orders by day]
[Listing activity][Source breakdown][Staff ranking when permitted]
```

The first viewport answers: how much sold, what is late, what is blocked, and where should the operator go next.

### Orders

```
[Orders title]                                      [Export]
[Overdue][Due today][Unprocessed][Processing][Shipped][Closed][All]
[Search] [+ Store] [+ Pipeline] [+ SLA] [+ Assignee] [Columns] [Saved views]
[Bulk action bar appears only with selection]
[Sticky, horizontally scrollable data table with sticky Actions column]
                                                    [Quick-view drawer]
```

Marketplace state is always the primary label. Internal pipeline and SLA stay adjacent but visually distinct.

### Order detail

```
[Back] [Order ID and marketplace state]                  [Internal pipeline]
[Ordered -> shipped -> payout progress]
[Hold or deadline banner when applicable]
[Line items and tracking                 ][SLA and assignment]
[Order finances with source labels       ][Buyer]
[Settlement and payout batch context     ][Manual process controls]
[Audit timeline]
```

### Messages

```
[Buyers | From eBay] [queue filters] [Store] [Sync] [Mark all read]
[Conversation list 320px][Thread and composer fluid][Buyer context 300px]
Mobile: list -> thread route-like transition -> context drawer
```

Internal notes use a distinct neutral surface and explicit "Internal note" label. AI only fills the editable composer.

### Finance

```
[Settlement | P&L | COGS | Balance and payouts] [Period] [Store] [Sync]
[Source-aware totals strip]
[Coverage or reconciliation banner]
[Primary financial table with CSV]
[Secondary unmatched, payout, or hold table]
[Formula and source footnote]
```

## Content and accessibility rules

- All user-facing copy is English, concise, sentence case, and stored close to the component that owns it.
- No fabricated values. Empty numeric cells render `·` with contextual explanation when needed.
- No em dash or decorative middle-dot chains in visible copy.
- Every icon-only button has an accessible name.
- Focus is visible on all interactive elements. Escape closes popovers, drawers, and dialogs.
- Sortable headers expose `aria-sort`. Status never depends on color alone.
- Motion uses transform and opacity only, lasts 120-240ms, and is removed by `prefers-reduced-motion`.
- The page never scrolls horizontally. Tables may scroll inside their own surface.

## Implementation boundaries

- Only `frontend/` is modified for implementation.
- Existing API routes, DTO fields, route URLs, query-key prefixes, RBAC behavior, SignalR invalidation, and business math remain intact.
- No local sample values are baked into components. Screenshots use only the local database returned by the existing API.
- The design system is custom CSS variables plus React components. It does not introduce a component library that competes with the product's information density.
