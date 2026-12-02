# UI System Polish Design

**Status:** Approved by the product owner on 2026-08-30.

## Goal

Polish the existing e-commerce operations dashboard into a clean, modern and readable SaaS interface without changing routes, business logic, API contracts, data flow or the current information architecture.

## Design read

This is a dense B2B e-commerce operations dashboard for support, fulfillment, finance and account-management teams. The visual direction is restrained enterprise SaaS: variance 3/10, motion 3/10 and density 8/10, implemented with Ant Design primitives and the existing Plus Jakarta Sans brand typography.

## Foundation

- Heading 1: 24px/32px, weight 700.
- Heading 2: 20px/28px, weight 700.
- Main body: 16px/24px.
- Compact table, toolbar and sidebar text: 14px/20px.
- Metadata and helper text: 12px/18px.
- Primary text: `#182033`.
- Secondary text: `#475467`.
- Metadata text: `#667085`.
- Disabled text: `#98A2B3`.
- Default controls: 40px high. Compact controls: 36px high.
- Control radius: 8px. Card radius: 12px.
- Spacing remains based on 4px and 8px increments.
- Interaction motion uses 180-220ms and respects `prefers-reduced-motion`.

## Component architecture

### DesignSystemProvider

Wrap the React application in Ant Design `ConfigProvider`. Map the existing light and dark theme tokens into Ant tokens instead of allowing Ant defaults to introduce a second visual language.

### AppSelect

Create one compatibility wrapper around Ant Design `Select`. It accepts the current native option children during migration, emits the current change-event shape so page-level business handlers remain unchanged, and supports typed `options`, search for long lists, clear focus states and full-width/compact variants.

All 56 native select instances in the 22 audited TSX files must render through `AppSelect`. No native select should remain in application TSX after migration.

### SourceIdentity

Keep the current reusable component name to avoid page churn, but redesign its internals as a source badge. Use small brand accents only: icon, label, border and subtle tint. Supported identities include Amazon, AliExpress, Walmart, eBay, Etsy and existing configured sources. LotusBay and Williams Sonoma must not return.

### MetricCard

Create a reusable KPI presentation component with `information`, `success`, `warning`, `danger` and `performance` tones. It contains an icon, label, tabular metric, optional helper text and optional real trend. Do not synthesize trend values.

## Navigation and hierarchy

- Sidebar labels use readable compact text.
- Hover adds a left-to-right underline with an approximately 180ms transition.
- Active state remains stronger than hover using accent text, a subtle tint and stronger weight.
- Page headings, section headings, labels, body copy and notes use a consistent hierarchy.

## Accessibility and responsive rules

- Maintain WCAG AA contrast for primary and secondary content.
- Preserve visible keyboard focus on every control.
- Do not rely on color alone for platform or status identity.
- Preserve the existing desktop/tablet layouts and validate 375px, 768px, 1024px and 1440px widths.
- Keep existing loading, empty and error behavior.

## Non-goals

- No route, navigation label, data shape, API request, permission rule or workflow changes.
- No large layout redesign.
- No fabricated metrics, trends or source platforms.
- No mixing another component system with Ant Design.

## Acceptance criteria

1. UI typography and neutral colors match this spec in light and dark modes.
2. No native `<select>` remains in `frontend/src/**/*.tsx`.
3. Source badges have recognizable, accessible platform identities.
4. Dashboard KPI cards are easier to scan and use semantic tones.
5. Lint, frontend tests and production build pass.
6. Core screens remain usable at the four target widths.

