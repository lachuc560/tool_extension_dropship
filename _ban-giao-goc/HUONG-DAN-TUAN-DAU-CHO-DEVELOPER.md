# Tuáº§n Ä‘áº§u vá»›i ManusOps (Manus Hub)

DÃ nh cho developer má»›i, chÆ°a biáº¿t gÃ¬ vá» há»‡ thá»‘ng. Äá»c file nÃ y trÆ°á»›c, rá»“i má»›i Ä‘á»c `BAN-GIAO-DEVELOPER.md` (chi tiáº¿t ká»¹ thuáº­t).

## 1. CÃ´ng ty lÃ m gÃ¬, app Ä‘á»ƒ lÃ m gÃ¬

CÃ´ng ty bÃ¡n hÃ ng trÃªn eBay (thá»‹ trÆ°á»ng Má»¹) theo hai mÃ´ hÃ¬nh:

- **Dropship:** tÃ¬m sáº£n pháº©m Ä‘ang bÃ¡n cháº¡y trÃªn Amazon/Walmart, Ä‘Äƒng bÃ¡n láº¡i trÃªn eBay vá»›i giÃ¡ cao hÆ¡n. KhÃ¡ch Ä‘áº·t trÃªn eBay thÃ¬ nhÃ¢n viÃªn mua hÃ ng tá»« Amazon/Walmart gá»­i tháº³ng tá»›i khÃ¡ch. LÃ£i = giÃ¡ bÃ¡n eBay âˆ’ giÃ¡ mua âˆ’ phÃ­ eBay.
- **POD (Print on Demand):** tá»± thiáº¿t káº¿ hÃ¬nh in (Ã¡o, cá»‘câ€¦), Ä‘Äƒng bÃ¡n; cÃ³ Ä‘Æ¡n má»›i in vÃ  gá»­i qua xÆ°á»Ÿng.

Team khoáº£ng 20 ngÆ°á»i, má»—i ngÆ°á»i phá»¥ trÃ¡ch má»™t sá»‘ cá»­a hÃ ng eBay. **Manus Hub** (domain manusops.com) lÃ  cÃ´ng cá»¥ ná»™i bá»™ gom má»i viá»‡c vÃ o má»™t chá»—: tÃ¬m hÃ ng â†’ táº¡o listing â†’ theo dÃµi Ä‘Æ¡n â†’ tráº£ lá»i khÃ¡ch â†’ xem tiá»n vá».

á»ž gÃ³c trÃªn trÃ¡i cÃ³ cÃ´ng táº¯c **POD / Dropship**: cÃ¹ng má»™t app, hai khÃ´ng gian lÃ m viá»‡c cÃ³ menu vÃ  dá»¯ liá»‡u riÃªng.

## 2. Tá»« Ä‘iá»ƒn nhanh

| Tá»« | NghÄ©a |
|---|---|
| Cá»­a hÃ ng (store/shop) | Má»™t tÃ i khoáº£n ngÆ°á»i bÃ¡n eBay, káº¿t ná»‘i vÃ o app qua OAuth |
| Listing | Má»™t tin Ä‘Äƒng bÃ¡n trÃªn eBay |
| Sáº£n pháº©m nguá»“n (source product) | Sáº£n pháº©m thÃ´ láº¥y tá»« Amazon/Walmartâ€¦ báº±ng extension, chÆ°a chá»‰nh sá»­a |
| Sáº£n pháº©m (product) | Sáº£n pháº©m Ä‘Ã£ chuáº©n hÃ³a (title, áº£nh, thÃ´ng sá»‘) sáºµn sÃ ng lÃ m listing |
| Item specifics / aspects | CÃ¡c thÃ´ng sá»‘ báº¯t buá»™c theo danh má»¥c eBay (Brand, Size, Colorâ€¦) |
| Fulfillment | Xá»­ lÃ½ Ä‘Æ¡n: mua hÃ ng, gá»­i hÃ ng, nháº­p mÃ£ váº­n Ä‘Æ¡n |
| COGS | GiÃ¡ vá»‘n (tiá»n mua hÃ ng). Thiáº¿u COGS thÃ¬ lá»£i nhuáº­n hiá»ƒn thá»‹ bá»‹ cao hÆ¡n thá»±c táº¿ |
| Payout / Settlement | Tiá»n eBay tráº£ vá» tÃ i khoáº£n ngÆ°á»i bÃ¡n |
| ZIK Analytics | Dá»‹ch vá»¥ tráº£ phÃ­ Ä‘á»ƒ nghiÃªn cá»©u sáº£n pháº©m bÃ¡n cháº¡y trÃªn eBay. App Ä‘Äƒng nháº­p ZIK báº±ng tÃ i khoáº£n cÃ´ng ty Ä‘á»ƒ kÃ©o dá»¯ liá»‡u |
| Terapeak | CÃ´ng cá»¥ nghiÃªn cá»©u cá»§a eBay; extension Ä‘á»c dá»¯ liá»‡u tá»« Ä‘Ã¢y |
| Sandbox / Production | eBay cÃ³ mÃ´i trÆ°á»ng thá»­ (Sandbox) vÃ  tháº­t (Production). MÃ¡y chá»§ Ä‘ang cháº¡y **Production** |

## 3. Äi má»™t vÃ²ng trong app (mÃ n hÃ¬nh â†’ code)

ÄÆ°á»ng dáº«n code frontend á»Ÿ `frontend/src/pages/`, backend á»Ÿ `src/EbayManager.Api/Features/`.

| Menu | LÃ m gÃ¬ | Frontend | Backend |
|---|---|---|---|
| Tá»•ng quan | Doanh thu, sá»‘ Ä‘Æ¡n, viá»‡c cáº§n lÃ m hÃ´m nay | `CatalogHubPage.tsx` (route `/dropship`, `/pod`) | `Dashboard/`, `Analytics/` |
| CÃ´ng viá»‡c | Viá»‡c Ä‘Æ°á»£c giao cho tá»«ng ngÆ°á»i | `MyWorkPage.tsx` | `Tasks/` |
| Nguá»“n sáº£n pháº©m | Sáº£n pháº©m thÃ´ tá»« extension | `SourceProductsPage.tsx`, `SourceProductDetailPage.tsx` | `SourceProducts/` |
| Sáº£n pháº©m trending | Sáº£n pháº©m/keyword/seller hot tá»« ZIK, Terapeak | `Trending*.tsx` | `Trending/`, `Integrations/Zik/` |
| Sáº£n pháº©m | Chuáº©n hÃ³a sáº£n pháº©m, xá»­ lÃ½ áº£nh, AI gá»£i Ã½ title | `ProductsPage.tsx`, `ProductDetailPage.tsx` | `Products/`, `Ai/` |
| Listing | ÄÄƒng/Ä‘á»“ng bá»™ listing lÃªn eBay | `ListingsPage.tsx`, `ListingDetailPage.tsx` | `Listings/` |
| Máº«u listing | Máº«u mÃ´ táº£, chÃ­nh sÃ¡ch | `TemplatesPage.tsx` | `ListingTemplates/` |
| Thu tháº­p sáº£n pháº©m | Äiá»u khiá»ƒn crawl | `CrawlerPage.tsx` | `SourceProducts/`, extension |
| Xuáº¥t CSV eBay | Táº¡o file CSV Ä‘á»ƒ Ä‘Äƒng hÃ ng loáº¡t báº±ng cÃ´ng cá»¥ cá»§a eBay | `EbayCsvPage.tsx` | `EbayCsv/` |
| AI Studio | Viáº¿t title/mÃ´ táº£ báº±ng AI, lÃ m áº£nh mockup | `AiStudio*.tsx`, `Mockup*.tsx` | `AiStudio/` |
| ÄÆ¡n hÃ ng | Danh sÃ¡ch Ä‘Æ¡n, tráº¡ng thÃ¡i, tiá»n thá»±c nháº­n | `OrdersPage.tsx`, `OrderFlowBoard.tsx`, `OrderDetail*.tsx` | `Orders/`, `Finance/` |
| Tin nháº¯n | Há»™p thÆ° vá»›i ngÆ°á»i mua | `InboxPage.tsx` | `Inbox/` |
| TÃ i chÃ­nh | P&L, payout, settlement, COGS | `FinancePage.tsx` | `Finance/` |
| PhÃ¢n tÃ­ch | BÃ¡o cÃ¡o | `AnalyticsPage.tsx` | `Analytics/` |
| Sá»©c khá»e tÃ i khoáº£n | Chá»‰ sá»‘ ngÆ°á»i bÃ¡n eBay (tá»‰ lá»‡ lá»—i, gá»­i trá»…) | `AccountHealthPage.tsx` | `AccountHealth/` |
| Cá»­a hÃ ng | Káº¿t ná»‘i/ngáº¯t store eBay (OAuth) | `EbayAccountsPage.tsx` | `EbayAccounts/` |
| ThÃ nh viÃªn, Team | NgÆ°á»i dÃ¹ng, phÃ¢n quyá»n theo team | `UsersPage.tsx`, `TeamsPage.tsx` | `Users/`, `Teams/`, `Auth/` |
| CÃ i Ä‘áº·t | AI, crawl bot, thÃ´ng bÃ¡o, tÃ­ch há»£p | `SettingsPage.tsx` | `Config/`, `AlertRules/`, `ApiKeys/` |

Component giao diá»‡n dÃ¹ng chung: `frontend/src/ui/`. Bá»‘ cá»¥c khung (menu trÃ¡i, thanh trÃªn): `frontend/src/components/AppLayout.tsx`. Router: `frontend/src/App.tsx`.

## 4. Ba luá»“ng chÃ­nh (Ä‘á»c code theo thá»© tá»± nÃ y)

**Luá»“ng 1: ÄÆ¡n hÃ ng tá»« eBay vÃ o app (quan trá»ng nháº¥t)**
1. Job `orders-sync` (`Features/Orders/OrderSyncJob.cs`) cháº¡y Ä‘á»‹nh ká»³ cho tá»«ng cá»­a hÃ ng.
2. Gá»i eBay Fulfillment API qua `Integrations/Ebay/EbaySellClient.cs` (model á»Ÿ `EbaySellModels.cs`).
3. LÆ°u vÃ o báº£ng Ä‘Æ¡n (`Entities/EbayOrder.cs`) qua `OrderService.cs`.
4. Job `finance-sync` kÃ©o phÃ­, payout, quáº£ng cÃ¡o â†’ `Features/Finance/` tÃ­nh Thá»±c nháº­n (`FinanceMath.cs`).
5. Frontend `OrdersPage.tsx` gá»i API, hiá»ƒn thá»‹ báº±ng cÃ¡c hÃ m trong `frontend/src/lib/orders.ts`.

**Luá»“ng 2: Tá»« sáº£n pháº©m Amazon Ä‘áº¿n listing eBay**
1. NhÃ¢n viÃªn má»Ÿ trang Amazon/Walmart, báº¥m extension (`extension/src/content.ts`, `extract.ts`) â†’ gá»­i vá» API báº±ng API key.
2. ThÃ nh Sáº£n pháº©m nguá»“n (`SourceProducts/`).
3. Chuyá»ƒn thÃ nh Sáº£n pháº©m, AI gá»£i Ã½ title/thÃ´ng sá»‘, xá»­ lÃ½ áº£nh (`Products/`, `Ai/`, `Integrations/Images/`).
4. Táº¡o listing, **ngÆ°á»i báº¥m ÄÄƒng** â†’ job `ListingPublishJob.cs` gá»i eBay. Há»‡ thá»‘ng khÃ´ng bao giá» tá»± Ä‘Äƒng.

**Luá»“ng 3: Tin nháº¯n ngÆ°á»i mua**
1. Job `inbox-poll` + webhook eBay (`EbayWebhookVerifier.cs`) â†’ `Features/Inbox/`.
2. `InboxPage.tsx` hiá»ƒn thá»‹; nhÃ¢n viÃªn tá»± soáº¡n vÃ  báº¥m gá»­i (cÃ³ máº«u tráº£ lá»i `MacroService.cs`).

## 5. Lá»‹ch tuáº§n Ä‘áº§u gá»£i Ã½

| NgÃ y | Viá»‡c | Xong khi |
|---|---|---|
| 1 | Äá»c file nÃ y + `BAN-GIAO-DEVELOPER.md`. Clone repo, cháº¡y local (má»¥c 4 file kia). Cháº¡y toÃ n bá»™ test | ÄÄƒng nháº­p Ä‘Æ°á»£c app local; test frontend vÃ  backend Ä‘á»u xanh |
| 1 | Táº¡o tÃ i khoáº£n eBay Developer + keyset **Sandbox** cá»§a riÃªng mÃ¬nh, káº¿t ná»‘i má»™t Sandbox seller vÃ o app local | Trang Cá»­a hÃ ng hiá»‡n store Sandbox |
| 2 | ÄÄƒng nháº­p manusops.com báº±ng tÃ i khoáº£n anh Minsu cáº¥p, báº¥m qua má»i menu, Ä‘á»‘i chiáº¿u vá»›i báº£ng má»¥c 3 | Biáº¿t má»—i mÃ n hÃ¬nh náº±m á»Ÿ file nÃ o |
| 2â€“3 | Äá»c 3 luá»“ng má»¥c 4 trong code, Ä‘áº·t breakpoint cháº¡y thá»­ luá»“ng 2 á»Ÿ local | Giáº£i thÃ­ch láº¡i Ä‘Æ°á»£c cho anh Minsu |
| 3 | Äá»c `docs/DEPLOY-SERVER.md`, `scripts/deploy.sh`. SSH vÃ o VPS chá»‰ Ä‘á»ƒ xem (`docker compose ps`, log) | KhÃ´ng thay Ä‘á»•i gÃ¬ trÃªn mÃ¡y chá»§ |
| 4â€“5 | Review nhÃ¡nh `ai/audit-bao-mat-20261104`, má»Ÿ PR vÃ o `main`, ghi láº¡i nháº­n xÃ©t | Anh Minsu duyá»‡t |
| 5 | Láº§n deploy Ä‘áº§u tiÃªn **cÃ³ anh Minsu Ä‘á»“ng Ã½**, theo má»¥c 6 `BAN-GIAO-DEVELOPER.md` | `/health` OK, app cháº¡y bÃ¬nh thÆ°á»ng |

## 6. Nhá»¯ng Ä‘iá»u tuyá»‡t Ä‘á»‘i khÃ´ng lÃ m

- KhÃ´ng deploy khi chÆ°a Ä‘Æ°á»£c anh Minsu Ä‘á»“ng Ã½. MÃ¡y chá»§ lÃ  production duy nháº¥t, cÃ³ Ä‘Æ¡n vÃ  tiá»n tháº­t.
- KhÃ´ng sá»­a/xÃ³a `/opt/ebay-manager/.env`, thÆ° má»¥c `keys/`, `backups/` trÃªn VPS. Äáº·c biá»‡t **khÃ´ng Ä‘á»•i `TOKEN_ENCRYPTION_KEY`** (Ä‘á»•i = máº¥t káº¿t ná»‘i má»i cá»­a hÃ ng eBay).
- KhÃ´ng cháº¡y lá»‡nh xÃ³a dá»¯ liá»‡u trá»±c tiáº¿p trÃªn database production. Cáº§n sá»­a dá»¯ liá»‡u thÃ¬ viáº¿t file `.sql`, Ä‘Æ°a anh Minsu xem trÆ°á»›c, cháº¡y báº±ng `deploy.sh --sql`.
- KhÃ´ng thÃªm tÃ­nh nÄƒng tá»± Ä‘Äƒng listing, tá»± nháº¯n khÃ¡ch, tá»± Ä‘áº·t hÃ ng hay tá»± thao tÃ¡c tiá»n. Má»i hÃ nh Ä‘á»™ng ra ngoÃ i eBay Ä‘á»u do ngÆ°á»i báº¥m.
- KhÃ´ng commit secret, khÃ´ng dÃ¡n secret vÃ o chat/issue.
- KhÃ´ng dÃ¹ng key eBay Production á»Ÿ mÃ¡y local.

## 7. Khi cáº§n há»i

- Lá»‹ch sá»­ vÃ¬ sao lÃ m tháº¿ nÃ y: tÃ¬m trong `LOI-CAN-SUA-20260904.md`, `HANDOFF-UX-TUNG-TRANG.md`, cÃ¡c file `HANDOFF-*.md`, `docs/superpowers/specs/`. Code trÆ°á»›c Ä‘Ã¢y Ä‘Æ°á»£c viáº¿t cÃ¹ng AI (AI, Codex) nÃªn cÃ¡c file Ä‘Ã³ ghi ráº¥t ká»¹ tá»«ng quyáº¿t Ä‘á»‹nh.
- Nghiá»‡p vá»¥ (Ä‘Æ¡n nÃ y tÃ­nh tiá»n tháº¿ nÃ o, nhÃ¢n viÃªn dÃ¹ng mÃ n nÃ o): há»i anh Minsu.
- Commit message vÃ  tÃ i liá»‡u trong repo Ä‘ang viáº¿t tiáº¿ng Viá»‡t; tiáº¿p tá»¥c nhÆ° váº­y.
