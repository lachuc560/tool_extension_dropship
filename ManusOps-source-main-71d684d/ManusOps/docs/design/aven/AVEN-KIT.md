# Aven UI — apply this interface to an existing system

You are restyling an app that already exists. Match this visual system exactly.
Do **not** copy Aven's domain (marketplace orders, Amazon, SKUs, staff names).
Map the host app's real screens onto these surfaces. Keep its data, routes, and behavior.

Drop `aven.css` in as a global stylesheet. Load Inter 400/500/600.
Use the class names already in that file. Do not invent a parallel kit (no extra purple theme, no shadcn default, no Tailwind gray dashboard).

## Feel

Quiet ops console. Warm paper, not cool gray. One sage accent used rarely.
Type is small, medium weight, slightly tight tracking. Cards float with a soft stacked shadow, not a 1px border.

## Tokens (do not drift)

| Role | Value |
|---|---|
| Canvas / page / sidebar | `#f6f5f3` |
| Ink | `#171a17` |
| Title charcoal | `#424242` |
| Nav / secondary text | `#5c5e63` |
| Muted | `#787979` |
| Screen muted | `#8a8f89` |
| Hairline | `#e2e3e3` |
| Accent (active nav, primary, done) | `#7cd56e` |
| Accent ink on sage | `#173812` / active nav `#121212` |
| Focus ring | `2px solid #40863a`, offset 3px |
| Font | Inter, 13px root, weights 400 and 500 only |
| Card radius | 20px |
| Control radius | 10–12px |
| Pill radius | 999px |
| Card shadow | `0 1px 1px rgba(0,0,0,.06), 0 3px 3px rgba(0,0,0,.06), 0 6px 6px rgba(0,0,0,.06), 0 12px 12px rgba(0,0,0,.04), 0 24px 24px rgba(0,0,0,.04)` |

Status colors are **badges only**, never full panels:

- Green badge: text `#239b44` on `#e8f6e3`
- Red: `#ed4b38` / `#fceae6`
- Amber: `#d89114` / `#faf1dc`
- Blue: `#427cff` / `#eaf0ff`
- Neutral: `#6e736d` / `#eff0ec`

Stat icon chips (36px, radius 12, white inset glow, icon `#eaf4e6`):

- Dark `#35343b` · Green `#24a450` · Sage `#6d9663`

## Hard rules

- No emoji. Icons are Lucide, stroke 1.3–1.6, 16–20px.
- No gradient heroes, no glass, no purple, no black `#000` body text.
- No font-weight 600/700 on titles. Titles are 500.
- Numbers are `tabular-nums`.
- Buttons press to `scale(0.96)`, 150ms. Disabled opacity 0.55.
- Do not put a border on white cards. Shadow is the edge.
- Sidebar is the same paper as the page. It is not a darker rail.
- Active nav is a sage pill filling the row, not a left bar.
- One primary action per view, sage. Secondary actions are white with a hairline.
- Destructive / SLA stays small (red pill), not a red button.

## Shell

```
.app-shell
  aside.sidebar          270px sticky, 100dvh, paper
    .brand-row           80px, wordmark 22/500 tracking -0.44px
    nav.navigation       groups, gap 24px, pad 0 12px
      .group-label       13px muted
      a.nav-item         38px, radius 8, icon + label + optional small badge
      a.nav-item.active  background accent
    .footer-nav          pinned bottom: settings-style links
  .workspace
    header.topbar        64px
      h1                 24/500 tracking -0.72px, color #424242
      .top-controls      search 238×32 radius 12, icon buttons 32, New (charcoal), avatar 32 circle
    main.page            pad 0 16px 16px
```

Collapse: sidebar 72px, hide labels. Below 900px the sidebar is off-canvas (`left: -280px`), opened with `.nav-open` and a scrim. Search collapses to a 32px icon. Below 560px stats stack to one column.

## Page recipes

Build new screens from these, in this order. Do not mix recipes on one page.

1. **Stat strip** — `.stats-strip` of 4 `.stat`. Icon chip + muted label + 22px value + tiny `.stat-badge`. Hairline divider between stats, not a card border.
2. **Toolbar** — `.toolbar` then `.secondary-toolbar`. Scope pills (`.scope`, selected = charcoal fill except the first which stays warm gray). Filter chips are white pills; selected chips invert to charcoal. A count sits in a 16px circle inside the chip.
3. **Board** — `.board-scroll` > `.board` of 5 `.flow-column` (radius 12, fill `#e9e8e6`). Last column `.done` is `#d7e6d3`. Cards are `.order-card` white, radius 14, the stacked shadow. Dim non-matching cards to opacity 0.5 until hover. Time pills: amber default, `.red` when late, `.neutral` when assigned and calm.
4. **Data card** — `.s-card`. Header is icon chip + title 15.5/500 + `.s-count` + `.s-subtitle`, actions on the right (`.s-action`, `.s-action-dark`, `.s-action-green`). Body is `.s-table` (no zebra, hairline row, last column right-aligned) or `.s-padded` facts.
5. **Split** — `.two-col` is 1.7fr / 1fr. `.product-layout` is fluid + 340px rail. `.inbox-layout` is 380px list + thread. Stack to one column under 1300px.
6. **Overlay** — scrim `rgba(23,26,23,.29)` + 2px blur. `.modal` is paper `#fbfbfa`, radius 22, max 460px. `.drawer` is the same, full height, radius `22px 0 0 22px`. Eyebrow is 9px uppercase tracking 1.5px muted. Title 24/500.
7. **Toast** — charcoal pill, bottom center, 6px sage dot, white 12px text.

## Class map (use these names)

| Need | Class |
|---|---|
| Page stack | `.screen-content` |
| White panel | `.s-card` `.s-padded` |
| Panel title row | `.s-card-header` `.s-heading-copy` `.s-subtitle` `.s-count` |
| Quiet button | `.s-action` |
| Charcoal button | `.s-action.s-action-dark` or `.new-button` |
| Sage button | `.primary-button` or `.s-action.s-action-green` |
| Ghost button | `.secondary-button` |
| Status | `.s-badge` + `.green` `.red` `.amber` `.blue` |
| Segmented control | `.s-tabs` > `button.current` |
| Filter chips | `.s-chips` > `.s-chip.current` |
| Table | `.s-table-scroll` > `table.s-table` |
| Person cell | `.s-person` + `.order-avatar` |
| Key/value | `dl.s-facts` |
| Progress | `.s-progress` > `span` |
| Note callout | `.s-note` `.s-note.green` |
| Big number | `.s-large-number` |

Avatar fills (24px circle, 10px white initial): `.av-slate .av-rust .av-teal .av-peach .av-olive .av-navy .av-clay .av-moss .av-wine .av-sand .av-pine .av-ink`.

## Markup skeleton

```html
<div class="app-shell">
  <aside class="sidebar">
    <div class="brand-row">
      <div class="brand"><span>Name</span></div>
    </div>
    <nav class="navigation">
      <div class="nav-group">
        <p class="group-label">Group</p>
        <a class="nav-item active" href="#"><span>Current</span></a>
        <a class="nav-item" href="#"><span>Other</span><small>3</small></a>
      </div>
    </nav>
  </aside>
  <div class="workspace">
    <header class="topbar">
      <div class="screen-title"><h1>Screen</h1></div>
      <div class="top-controls">
        <button class="new-button">New</button>
        <button class="profile-button">LT</button>
      </div>
    </header>
    <main class="page">
      <div class="screen-content">
        <section class="stats-strip"><!-- .stat × 4 --></section>
        <article class="s-card"><!-- header + table --></article>
      </div>
    </main>
  </div>
</div>
```

## How to apply it

1. Read the host app. List its real screens. Do not add Aven's screens.
2. Link `aven.css` globally. Remove competing resets that set a gray background, Inter-overriding fonts, or `button { background }`.
3. Wrap the authenticated app in the shell. Point nav at existing routes. Active item = exact path.
4. Rebuild each screen with the recipe that fits: metrics → stat strip, lists → s-card + table, pipelines → board, detail → drawer, confirm → modal.
5. Keep the host's copy, language, and data. Only the chrome changes.
6. Check 390px: no horizontal page overflow (boards may scroll inside `.board-scroll`), tap targets at least 32px, sidebar off-canvas.

## Do not

- Do not restyle `aven.css` "to fit the brand" unless the user names a new accent. Sage stays `#7cd56e`.
- Do not introduce a second card style.
- Do not use emoji, stock illustrations, or gradient meshes.
- Do not copy Aven seed data, order stages, or marketplace names into the other system.
