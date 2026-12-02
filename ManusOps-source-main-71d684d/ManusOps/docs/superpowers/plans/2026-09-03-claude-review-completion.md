# AI Review and Completion Implementation Plan

> **For AI Code:** Required sub-skill: use executing-plans to implement this plan task-by-task. Stop before any production deployment or eBay Production switch unless the project owner explicitly approves it.

**Goal:** Review the current ManusOps source snapshot, close testable gaps in the Extension-to-product-to-draft-listing workflow, and return a verified clean release without weakening human approval, team scoping, or secret handling.

**Architecture:** Keep the Chrome MV3 Extension as an untrusted capture client. The ASP.NET Core API authenticates the employee API key, stores a team-scoped source snapshot and Product, then Hangfire runs Cloudflare image hosting and AI suggestions. React exposes review/apply controls; only a ready and human-reviewed Product may enter a multi-shop draft-listing flow.

**Tech Stack:** .NET 10, ASP.NET Core, EF Core, PostgreSQL, Hangfire, Redis, SignalR, React, TypeScript, Vite, TanStack Query, Ant Design, Chrome Manifest V3, esbuild, Vitest, xUnit, Docker Compose.

---

### Task 1: Establish a trustworthy baseline

**Files:**
- Read: `AGENTS.md`
- Read: `HANDOFF-AI-REVIEW.md`
- Read: `docs/plans/2026-08-31-extension-product-import-design.md`
- Read: `extension/HANDOFF-AI-REVIEW.md`
- Verify: `EbayManager.slnx`, `frontend/package.json`, `extension/package.json`

**Step 1: Record the package identity**

Read `AI-REVIEW-MANIFEST.txt`. The review archive intentionally has no `.git`
directory, so do not treat missing Git history as a source error.

**Step 2: Run the backend baseline**

Run: `dotnet test EbayManager.slnx --no-restore`  
Expected: 115 tests pass, zero failures.

**Step 3: Run the frontend baseline**

Run: `cd frontend && npm ci && npm run lint && npm test -- --run && npm run build`  
Expected: lint succeeds, 13 tests pass, Vite production build succeeds.

**Step 4: Run the Extension baseline**

Run: `cd extension && npm ci && npm test -- --run && npx tsc --noEmit && npm run build`  
Expected: 3 tests pass and three bundles are generated in `dist`.

**Step 5: Classify failures before editing**

Separate source regressions from missing local services/credentials. Never bypass a failing
authorization, readiness or publish guard to make a test green.

### Task 2: Expand Extension extractor regression coverage

**Files:**
- Modify: `extension/src/extract.test.ts`
- Modify only as required: `extension/src/extract.ts`
- Verify: `extension/manifest.json`

**Step 1: Add failing fixtures for stable identifiers**

Create small sanitized DOM fixtures for Amazon ASIN, eBay item ID, Walmart product ID,
Zoro SKU, AliExpress item ID, Staples SKU and a hostname-prefixed generic Website SKU.
Assert `source`, `sourceProductId`, `sourceUrl`, title and currency.

**Step 2: Add failing fixtures for rich Dropship data**

For Walmart/Amazon/AliExpress, assert brand/model/MPN/GTIN when present, visible spec
table values, availability and at least one variant dimension. Missing data must remain
missing; do not invent defaults.

**Step 3: Add failing fixtures for image normalization**

Assert original-quality URL transformations for Amazon, Etsy, eBay and Shopify, dedupe
behavior and the 12-image maximum.

**Step 4: Implement the smallest extractor changes**

Prefer source-specific helper changes. Preserve JSON-LD → Open Graph → site selector
fallback order and keep generic host matching strict.

**Step 5: Verify Extension**

Run: `cd extension && npm test -- --run && npx tsc --noEmit && npm run build`  
Expected: all old and new tests pass; no MV3 CSP violation is introduced.

### Task 3: Re-audit server import, enrichment and listing gates

**Files:**
- Verify/modify: `src/EbayManager.Api/Features/SourceProducts/SourceProductService.cs`
- Verify/modify: `src/EbayManager.Api/Features/Products/ProductEnrichmentService.cs`
- Verify/modify: `src/EbayManager.Api/Features/Products/ImageProcessingService.cs`
- Verify/modify: `src/EbayManager.Api/Features/Listings/ListingService.cs`
- Verify/modify: `tests/EbayManager.Api.Tests/SourceProductImportTests.cs`
- Verify/modify: `tests/EbayManager.Api.Tests/ImageProcessingTests.cs`
- Verify/modify: `tests/EbayManager.Api.Tests/ListingBulkAndVariantTests.cs`

**Step 1: Add or confirm import boundary tests**

Verify API-key team attribution, channel/source allowlist, 1 MB/rate-limit behavior where
practical, duplicate imports creating separate rows, source fingerprint retention and no
shop ID accepted in the import payload.

**Step 2: Add or confirm enrichment state tests**

Cover Pending/Processing/Ready/Failed, partial image failures, retry behavior, heuristic AI
warning without a real AI key and audit creation when a user applies a suggestion.

**Step 3: Add or confirm draft-listing guard tests**

Assert listing creation is rejected until image Ready + AI Ready + human review. Assert
bulk create stays bounded to 500 pairs, same-team only, duplicate SKU is skipped per shop,
and a new record starts as `Draft`.

**Step 4: Preserve explicit publish semantics**

Do not remove the manual publish endpoint, but confirm it is never called by import,
enrichment, AI apply or bulk draft creation.

**Step 5: Verify backend**

Run: `dotnet test EbayManager.slnx --no-restore`  
Expected: all existing and new tests pass.

### Task 4: QA the human review and multi-shop web flow

**Files:**
- Verify/modify: `frontend/src/pages/ProductsPage.tsx`
- Verify/modify: `frontend/src/pages/ProductDetailPage.tsx`
- Verify/modify: `frontend/src/components/BulkPushPanel.tsx`
- Verify/modify: `frontend/src/pages/SourceProductsPage.tsx`
- Verify/modify: `frontend/src/pages/CrawlerPage.tsx`
- Add tests under: `frontend/src/features` or colocated component test files

**Step 1: Verify state visibility**

Every Pending/Processing/NeedsReview/ReadyToList/Failed state needs truthful label, helper
copy and available action. Never render empty data as zero success.

**Step 2: Verify the approval boundary**

Before human approval, shop selection must be disabled or absent. After approval, the CTA
must open the product × shop draft matrix without publishing.

**Step 3: Verify dense-data usability**

Test empty, one-row and long-table cases on desktop and tablet. Preserve readable typography,
visible keyboard focus, usable drawers/dialogs and Vietnamese user-facing copy.

**Step 4: Add focused UI tests**

Test readiness filtering, disabled bulk listing for unready products, product × shop count
and source badge identity without rewriting business handlers.

**Step 5: Verify frontend**

Run: `cd frontend && npm run lint && npm test -- --run && npm run build`  
Expected: lint, tests and production build all pass.

### Task 5: Validate real integrations in staging

**Files:**
- Configure outside source: server `.env`
- Read: `.env.example`
- Read: `docs/DEPLOY-SERVER.md`
- Observe: Hangfire jobs, application logs and Cloudflare Images dashboard

**Step 1: Use staging/Sandbox credentials only**

Keep `EBAY_ENVIRONMENT=Sandbox`. Add Cloudflare and AI secrets only to the server secret
store or `.env`; never commit or paste them into the report.

**Step 2: Run one POD and one Dropship import end-to-end**

Confirm employee/team attribution, immutable source URL, Cloudflare-hosted product image,
AI proposal, human apply and draft-listing creation for selected shops.

**Step 3: Exercise failure paths**

Test invalid API key, blocked image URL, Cloudflare error, AI error and retry. Capture
redacted evidence and confirm the UI does not claim success prematurely.

**Step 4: Test real source pages**

Use at least two products per primary source, including one variant product. Record source,
field coverage and date; do not include customer data or credentials.

### Task 6: Package and hand back safely

**Files:**
- Verify: `scripts/package-server-release.sh`
- Verify: `scripts/package-extension-release.sh`
- Verify: `scripts/package-AI-review.sh`
- Verify: `scripts/package-extension-review.sh`
- Update if scope changes: `docs/RELEASE-NOTES.md`

**Step 1: Run final verification from clean dependencies**

Repeat backend, frontend and Extension commands from Task 1. Run `git diff --check` when
working in a Git checkout.

**Step 2: Inspect migrations and Compose**

Confirm EF has no unintended pending model changes and validate `docker-compose.prod.yml`
without printing secrets.

**Step 3: Build clean archives**

Use the package scripts. Confirm archives contain source/handoff but exclude `.env`, keys,
`node_modules`, build caches, backups and nested unrelated projects.

**Step 4: Verify archive integrity**

Run `tar -tzf` or `unzip -tq`, verify SHA-256 and inspect a sampled file list. A checksum
without content inspection is not sufficient.

**Step 5: Return a concise evidence report**

Report files changed, automatic tests, manual sources tested, integration evidence, known
external blockers and archive paths/checksums. Do not deploy production until explicitly asked.

