# ManusOps Importer Extension 0.9.0 Completion Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Verify the current Extension 0.9.0 against live POD/Dropship pages and ManusOps, fix only reproduced defects, then produce a safe employee release.

**Architecture:** The MV3 Extension extracts product data in the active tab and sends it to the existing ManusOps import API with a per-user key. ManusOps stores an immutable source snapshot, creates a draft Product, rehosts images and generates AI suggestions on the server; shop selection remains in the web app after human review.

**Tech Stack:** TypeScript 5.8, Chrome MV3, esbuild, Vitest/jsdom, ASP.NET Core .NET 10, React/Vite, PostgreSQL/Hangfire.

**Spec:** `extension/HANDOFF-AI-REVIEW.md`

## Global Constraints

- Preserve current API/data flow and the `Pod`/`Dropship` channel contract.
- AI only suggests; a human reviews and applies it.
- Shop selection stays on the website after enrichment and review.
- Never auto-publish or change the eBay Production switch.
- Never copy API keys, secrets, cookies or buyer data into fixtures, logs, docs or packages.
- Add no source beyond the canonical lists in `SourceCatalog.cs` without Minsu's explicit request.

---

### Task 1: Freeze and verify the baseline

**Files:**
- Read: `AGENTS.md`
- Read: `extension/package.json`
- Read: `extension/manifest.json`
- Read: `extension/src/extract.ts`
- Read: `extension/src/popup.ts`
- Test: `extension/src/extract.test.ts`
- Test: `extension/src/popupNotice.test.ts`

**Interfaces:**
- Consumes: current `main` checkout and the version values in the three Extension version locations.
- Produces: a baseline record containing HEAD, Extension commit, dirty files and exact test counts.

- [ ] **Step 1: Record the repository state**

```bash
cd /Users/loveminsu/Desktop/Ebay-Manager-Grok
git status --short --branch
git log -1 --oneline
git log -1 --oneline -- extension
```

- [ ] **Step 2: Confirm version consistency**

```bash
node -p "require('./extension/package.json').version"
node -p "require('./extension/manifest.json').version"
rg -n "EXTRACTOR_VERSION" extension/src/extract.ts
```

Expected before any new release bump: all three values are `0.9.0`.

- [ ] **Step 3: Run the Extension baseline**

```bash
cd extension
npm ci
npm test -- --run
npx tsc --noEmit
npm run build
```

Expected baseline: 25 tests pass and `dist/background.js`, `dist/content.js`, `dist/popup.js` are rebuilt.

### Task 2: Complete the real-page matrix

**Files:**
- Modify only when a defect is reproduced: `extension/src/extract.ts`
- Test: `extension/src/extract.test.ts`
- Update evidence: `extension/HANDOFF-AI-REVIEW.md` or a new dated QA report under `docs/`

**Interfaces:**
- Consumes: `extractProduct(): ExtractedProduct` from `extension/src/extract.ts`.
- Produces: verified source, ID, title, price/currency, images, specifics and variants for two public pages per source.

- [ ] **Step 1: Load the real Extension**

Build `extension/`, open `chrome://extensions`, enable Developer mode, choose **Load unpacked**, and select the `extension/` directory. Reload the Extension and product tab after every source change.

- [ ] **Step 2: Test the eight-source matrix**

For Amazon, eBay, Walmart, AliExpress, Etsy, Zoro, Staples and one Shopify/WooCommerce Website, test two current product pages. Prefer one page with variants and one without. Record public URL, detected source/ID, price/currency, image count, specific count and variant groups.

- [ ] **Step 3: Capture a minimal failing fixture before code changes**

If a page fails, copy only the smallest sanitized HTML/JSON-LD fragment needed to reproduce it into a new Vitest case in `extension/src/extract.test.ts`. Assertions must name the exact expected fields, for example:

```ts
expect(product.source).toBe('Walmart')
expect(product.currency).toBe('USD')
expect(product.images[0]).toContain('walmartimages.com')
expect(product.itemSpecifics.Brand).toBe('Example')
```

- [ ] **Step 4: Prove the regression test is red**

```bash
npx vitest run src/extract.test.ts -t "descriptive live layout name"
```

Expected: fail on the same field observed in Chrome.

- [ ] **Step 5: Apply the smallest source-scoped fix**

Change only the relevant collector/parser branch in `extension/src/extract.ts`. Keep generic fallback behavior, the 12-image limit, URL upgrades and junk filtering unchanged unless the fixture proves a shared rule is wrong.

- [ ] **Step 6: Prove green and retest the real URL**

Run the named test, full Extension suite, TypeScript and build. Reload the Extension and verify the original URL plus one unaffected source.

### Task 3: Verify popup behavior and team safety

**Files:**
- Modify only when needed: `extension/src/popup.ts`
- Modify only when needed: `extension/popup.html`
- Modify only when needed: `extension/popup.css`
- Test pure behavior: `extension/src/popupNotice.test.ts` or a new focused pure module test

**Interfaces:**
- Consumes: `chrome.storage.local`, `GET /api/extension/ping`, `POST /api/source-products/import`.
- Produces: an accessible preview/import flow that never leaks credentials and rejects source/channel mismatch before request.

- [ ] **Step 1: Exercise every popup state**

Use keyboard only to test configuration, connection, channel, POD kind, refresh and import. Verify loading, non-product error, source mismatch, invalid key, server error, non-USD warning and success states.

- [ ] **Step 2: Verify credential handling**

Confirm the key exists only in `chrome.storage.local` and the `X-Api-Key` header. Inspect built ZIP and logs; no complete `emk_live_...` value may appear.

- [ ] **Step 3: Fix only reproduced popup defects**

Move deterministic behavior into a pure function when a regression test is practical, add the failing test, then change the DOM controller. Do not add a framework or dependency.

- [ ] **Step 4: Re-run keyboard and visual checks**

Confirm focus is visible, buttons have readable labels, disabled/import-busy states are distinct, and all user-facing copy is Vietnamese.

### Task 4: Verify Extension-to-product integration

**Files:**
- Test first if a server defect appears: `tests/EbayManager.Api.Tests/SourceProductImportTests.cs`
- Modify only for a reproduced contract defect: `src/EbayManager.Api/Features/SourceProducts/SourceProductService.cs`
- Modify only for a reproduced allowlist defect: `src/EbayManager.Api/Common/Catalog/SourceCatalog.cs`
- Modify only for a reproduced display defect: `frontend/src/pages/CrawlerPage.tsx`, `frontend/src/pages/SourceProductsPage.tsx`, `frontend/src/pages/ProductDetailPage.tsx`

**Interfaces:**
- Consumes: `ImportSourceProductRequest` with `X-Api-Key` auth.
- Produces: one POD Product and one Dropship Product linked to source snapshots, followed by human-reviewed enrichment.

- [ ] **Step 1: Create or select a temporary personal API key**

Create it inside ManusOps and paste it directly into the Extension popup. Never place it in shell history, source, docs or chat.

- [ ] **Step 2: Import one POD and one Dropship product**

Use two public products from the live-page matrix. Confirm the popup returns a Product link for the correct channel.

- [ ] **Step 3: Verify stored fields in the web UI**

Compare source snapshot and Product for source/URL/importer, channel/pod kind, price/currency, images, item specifics and variants. Record mismatches before changing code.

- [ ] **Step 4: Verify enrichment and listing gate**

Observe real Cloudflare and AI states. Apply the AI suggestion manually. Confirm shop selection is unavailable before `ReadyToList` and available afterward; create Draft only, without publishing.

- [ ] **Step 5: Add a backend regression test before any contract fix**

Reproduce the exact mismatch in `SourceProductImportTests.cs`, run the named test red, implement the smallest correction, then run the complete backend suite.

### Task 5: Package, canary and update ManusOps when required

**Files:**
- Use: `scripts/package-extension-review.sh`
- Use: `scripts/package-extension-release.sh`
- Use only if web/API changed: `scripts/deploy.sh`
- Update: `extension/README.md` and version fields only when release behavior changed

**Interfaces:**
- Consumes: verified source, rebuilt `dist/` and clean packaging scripts.
- Produces: source-review ZIP, installable ZIP, SHA-256 files and optional verified server deployment.

- [ ] **Step 1: Run the full verification gate**

Run Extension tests/type-check/build, backend tests, and frontend lint/tests/build. Stop if any command fails.

- [ ] **Step 2: Package both audiences**

```bash
cd /Users/loveminsu/Desktop/Ebay-Manager-Grok
release_id="$(date -u +%Y%m%dT%H%M%SZ)"
./scripts/package-extension-review.sh "$release_id"
./scripts/package-extension-release.sh "v0.9.0-$release_id"
```

The review ZIP contains TypeScript/tests/dist; the employee ZIP contains only manifest, popup assets and built bundles.

- [ ] **Step 3: Verify archive safety**

Run `shasum -a 256 -c` on both checksum files, `unzip -t` on both archives, and inspect `unzip -Z1`. Reject archives containing `.env`, `node_modules`, Git history, API keys or secret-like values.

- [ ] **Step 4: Canary the employee ZIP**

Install the packaged folder on one Chrome profile, test ping and one import, then distribute it to other staff only after the canary succeeds.

- [ ] **Step 5: Deploy only when application code changed**

If backend/frontend changed, run `./scripts/deploy.sh`, verify backup/release manifest, `https://manusops.com/health`, the served bundle and API logs. Do not use `--sync` for an Extension-only change. If only Extension files changed, do not redeploy the website.

- [ ] **Step 6: Deliver the evidence report**

Return exact files changed, test counts, real-page matrix, import results, release filenames/checksums, deploy status and every remaining external blocker.
