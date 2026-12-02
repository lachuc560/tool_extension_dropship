# ĐỀ BÀI CHO CODEX — Item specifics theo danh mục eBay cho trang sửa sản phẩm (2026-09-14)

Cách làm việc: Codex làm **một task một lần** (E1 → E4), đúng phạm vi file ghi trong task, kèm test, nộp patch/nhánh
`codex/E<n>-…`. AI (Fable) review theo **Tiêu chí nghiệm thu** rồi ghép `main` và deploy bằng `./scripts/deploy.sh`
(có migration thì vps-up.sh tự backup DB + chạy migration). Minsu duyệt giao diện trên manusops.com. Không làm task khác "tiện tay".

Bối cảnh bắt buộc đọc trước: `AGENTS.md`, `CODEX-TASKS-20260906-LISTING.md` (quy ước chung, L1–L4 đã ghép),
`HANDOFF-AI-NEXT-20260914.md` (trạng thái production, Cloudflare/AI chưa cấu hình). Stack: ASP.NET Core 10 + EF Core
(Postgres, migration ở `src/EbayManager.Api/Data/Migrations`, InMemory cho test) · React 19 + TypeScript + react-query + CSS tay ·
antd chỉ dùng `Select` qua `components/AppSelect.tsx`.

Lệnh kiểm tra chuẩn (phải xanh trước khi nộp):
```
dotnet test EbayManager.slnx --no-restore
cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build
```
Tạo migration: `dotnet ef migrations add <Tên> --project src/EbayManager.Api --output-dir Data/Migrations` (giữ đúng thư mục
đang dùng, cập nhật `AppDbContextModelSnapshot.cs`). Migration mới nhất hiện tại: `20260914085616_AddTeamSourceMarkups`.

Quy ước: chữ trên giao diện tiếng Việt; **không bịa dữ liệu** (thiếu thì để trống và ghi "Chưa có…", tuyệt đối không đoán
Author/ISBN/Publisher khi nguồn không nói); không thêm thư viện mới (dropdown dùng `AppSelect`, đã có `showSearch`);
không đụng `.env`/secret/eBay Production; eBay mặc định **Sandbox**; **không tự Publish/List** — listing vẫn là `Draft`, đăng
eBay vẫn do người bấm; AI chỉ **đề xuất**, người duyệt mới lưu. Giữ nguyên cách ly team và quy tắc nhân viên chỉ thấy shop
được gán (`EbayAccountService.VisibleAccounts`). Ghi chú trong code bằng tiếng Việt, nói **vì sao**.

## Vì sao có đợt này (yêu cầu của Minsu)

Trang sửa sản phẩm đang coi item specifics là **một ô văn bản "Tên=Giá trị"**, trong khi form listing của eBay chia theo
danh mục: nhóm **Required** (sách: Author, Book Title, Language, ISBN) và nhóm **Additional** có số lượt tìm (Topic, Publisher,
Format, Genre, Book Series, Publication Year, Original Language, Features, Edition…), mỗi ô là dropdown giá trị gợi ý hoặc nhập tự do.

Ví dụ thật cần làm được: snapshot Walmart sách "The Wicked Series Box Set" crawl ra 21 thuộc tính **tên kiểu Walmart**
(`Brand=Gregory Maguire`, `Book format=Hardcover`, `Publication date=October, 2024`, `Series title=Wicked Years`,
`Publisher=HarperCollins Publishers`, `Language=English`, `Genre=Literature & Fiction`, `Recording time=0 min`,
`Number in series=0`, `Is collectible=N`, `Assembled product weight=0.65 oz`…), ISBN `9780063399785` chỉ nằm trong URL/tiêu đề.
eBay cần: `Author=Gregory Maguire`, `Book Title`, `Language=English`, `ISBN=9780063399785`, `Format=Hardcover`,
`Publication Year=2024`, `Book Series=Wicked Years`. Tức là phải có lớp **ánh xạ tên nguồn → aspect eBay theo danh mục**,
**bỏ rác** (`0`, `N`, `0 min`) và **chuẩn hoá giá trị** (năm rút từ ngày).

## Hiện trạng đã kiểm (để không làm lại)

- `EbaySellClient.GetCategoryAspectsAsync` (`src/EbayManager.Api/Integrations/Ebay/EbaySellClient.cs:211-249`) gọi
  `get_item_aspects_for_category` nhưng **chỉ đọc** `localizedAspectName`, `aspectRequired`, `aspectUsage`. Đang **bỏ hết**
  `aspectValues[]`, `aspectMode` (FREE_TEXT/SELECTION_ONLY), `itemToAspectCardinality` (SINGLE/MULTI), `aspectDataType`
  (STRING/NUMBER/DATE), `aspectMaxLength`, `aspectEnabledForVariations`, `expectedRequiredByDate`.
  `CategoryAspect` chỉ có `Name/Required/Recommended` (`Integrations/Ebay/EbaySellModels.cs:89-94`, interface dòng 267-270).
- Category tree id là **bảng cứng theo marketplace** (`EbaySellClient.cs:12-34`); repo **chưa** gọi `get_default_category_tree_id`
  nên chưa có `categoryTreeVersion` để làm khoá cache.
- `SuggestCategoriesAsync` (`EbaySellClient.cs:134-180`) và `GetCategoryAsync` (`EbaySellClient.cs:181-209`) đã có, trả
  `EbayCategorySuggestion { CategoryId, Name, Path, Leaf }`.
- **Aspects/category đang phụ thuộc token của một shop**: `EbayAccountService.SuggestCategoriesAsync`
  (`Features/EbayAccounts/EbayAccountService.cs:146-173`) nhận `accountId` và dùng `GetValidAccessTokenAsync`; endpoint là
  `GET /api/ebay-accounts/{id}/category-suggestions` (`EbayAccountsController.cs:45-54`); frontend `components/CategorySuggest.tsx:12-24`
  bắt buộc có `accountId` ("Chọn cửa hàng eBay trước").
- **Đã có application token**: `EbayAuthClient.GetApplicationTokenAsync` (`Integrations/Ebay/EbayAuthClient.cs:84-111`,
  interface `EbayAuthModels.cs:79`) dùng `client_credentials` + scope `api_scope`, có cache trong bộ nhớ và semaphore; hiện chỉ
  `EbayNotificationPublicKeyClient.cs:70` dùng. Taxonomy API nhận application token → **E1 dùng cái này, không cần chọn shop**.
- `AiSuggestionService.SuggestAspectsAsync` (`Features/Ai/AiSuggestionService.cs:76-139`) tự chọn shop Active mới nhất của team
  để lấy token; không có shop thì rơi về `DefaultAspects()` = Brand/Type/Color/Material (dòng 189-195) và cảnh báo.
  Endpoint `POST /api/products/{id}/ai/aspects` (`Features/Ai/AiSuggestionsController.cs:35`), trả
  `{ suggestions, missingRequiredAspects, warnings, categoryId, marketplaceId, source, label }`.
- `HeuristicAiTextClient.SuggestAspectsAsync` (`Integrations/Ai/HeuristicAiTextClient.cs:30-50`) chỉ suy giá trị từ
  title/description/aspect hints cho đúng danh sách required/recommended được truyền vào — **không bịa**. Production đang chạy
  heuristic vì `AI_API_KEY` còn rỗng.
- `ListingService` kiểm aspect bắt buộc **chỉ theo tên** (`Features/Listings/ListingService.cs:645-651`): lấy required, so
  `listing.Product.Aspects` theo tên, thiếu thì `errors["aspects"]`. Không kiểm giá trị có nằm trong `aspectValues`, không kiểm
  cardinality. `ToInventory` (`ListingService.cs:669-696`) gom aspects thành `Dictionary<string,string[]>` và rút Brand/MPN/UPC/EAN.
  `ResolveCategoryAsync` (`ListingService.cs:782-801`): `target.CategoryId` → `request.CategoryId` → `template.DefaultCategoryId`
  → rỗng; **không có category trên Product**.
- Precheck cặp product × shop: `ListingService.PrecheckAsync` (`ListingService.cs:134-155`) + `PairRejection`
  (`ListingService.cs:169-185`) với outcome `Ok/Duplicate/ProductNotReady/StoreNotActive/TeamMismatch/CurrencyMismatch`.
  **Chưa** có outcome nào cho "thiếu aspect bắt buộc" hay "chưa chọn danh mục".
- **`Product` chưa có `CategoryId`/`MarketplaceId`** (`Entities/Product.cs:1-43`) → phải thêm bằng migration.
  `ProductAspect` chỉ có `Name/Value` (`Entities/ProductAspect.cs:3-10`) → chưa biết giá trị từ crawl, AI hay người nhập.
  Danh mục hiện chỉ nằm ở `ListingTemplate.DefaultCategoryId` (`Entities/ListingTemplate.cs:14`, POD) và `Listing.CategoryId`
  (`Entities/Listing.cs:16`, `AppDbContext.cs:237` maxLength 40).
- Import Extension copy **nguyên xi** item specifics nguồn thành `ProductAspect` (`Features/SourceProducts/SourceProductService.cs:239-247`
  và `388-396`), sau khi chuẩn hoá nhẹ ở dòng 143-157 (trim, bỏ rỗng, tên ≤ 100, giá trị ≤ 400, tối đa 100 cặp). Nên rác kiểu
  `Recording time=0 min` vào thẳng sản phẩm.
- `ProductService.SaveAsync` **xoá hết rồi ghi lại** toàn bộ `ProductAspects` mỗi lần lưu (`Features/Products/ProductService.cs:252-289`,
  validate ở `183-200`). `ProductEnrichmentService.ApplyAiAsync` (`Features/Products/ProductEnrichmentService.cs:106-126`) chỉ thêm
  aspect còn thiếu hoặc điền vào ô rỗng, rồi đặt `ContentReviewedAt`.
- `ProductEnrichmentState.CanCreateListing` (`Features/Products/ProductEnrichmentState.cs:23-26`) = ảnh Ready + AI Ready +
  `ContentReviewedAt` — **chưa** đòi danh mục/aspect bắt buộc.
- Giao diện: `frontend/src/pages/ProductDetailPage.tsx:421` là `<textarea>` "Item specifics (Tên=Giá trị)", dòng 423 là ô
  "Category ID để AI đề xuất" (chỉ dùng cho nút AI, **không được lưu**), state ở dòng 113-117, parse khi lưu ở dòng 171-174,
  gọi AI ở dòng 194-209. `types.ts:348` khai báo `aspects: { name: string; value: string }[]`.
  `TemplatesPage.tsx:218` cũng là textarea "Thuộc tính mặc định (Tên=Giá trị)". `BulkPushPanel.tsx:169-172,411-414` nhập
  category bằng ô ID + `CategorySuggest`.
- Hạ tầng cache: **Redis đã có sẵn** (`StackExchange.Redis` trong csproj, `REDIS_CONNECTION` ở `docker-compose.prod.yml`,
  `RedisOAuthStateStore` đăng ký ở `Program.cs:233`), nhưng test dùng InMemory và **không có Redis** → cache aspect phải nằm ở
  **bảng DB** để test chạy được, Redis chỉ là lớp phụ (không bắt buộc trong đợt này).
- Test giả lập: `tests/EbayManager.Api.Tests/FakeEbaySellClient.cs:160-191` trả danh sách aspect cứng và category
  `9999` = không phải lá → phải mở rộng fake khi thêm metadata.
- Extension (không sửa trong đợt này): `extension/src/extract.ts:724-748` gom item specifics; Walmart lấy
  `walmart.idml.specifications` nên tên giữ nguyên kiểu Walmart; `Brand` lấy `walmart.product.brand`; **ISBN không được trích**
  (chỉ nằm trong URL/tiêu đề). Fixture Walmart sách có sẵn ở `extension/src/extract.test.ts:735-760`.

---

## E1 — Backend: metadata aspect đầy đủ + endpoint có cache + danh mục lưu trên Product (ưu tiên cao) — Codex code · AI review — ✅ Codex xong (77339bf), AI review + ghép main 1c92e0f, deploy 20260914T100247Z; 305/305 backend

**Vấn đề.** Muốn dựng form giống eBay thì phải biết mỗi aspect có **giá trị gợi ý** nào, được **nhập tự do** hay **chỉ chọn**,
**một hay nhiều giá trị**, kiểu dữ liệu và độ dài. Client hiện vứt hết những thứ đó (`EbaySellClient.cs:211-249`). Ngoài ra
danh mục đang phải gõ lại ở mọi nơi vì `Product` không lưu `CategoryId`, và mỗi lần hỏi aspect lại phải mượn token của một shop.

**Logic.**
1. `CategoryAspect` (`EbaySellModels.cs:89-94`) thêm: `Usage` (string: `REQUIRED`/`RECOMMENDED`/`OPTIONAL`), `Mode`
   (`FREE_TEXT`/`SELECTION_ONLY`), `Cardinality` (`SINGLE`/`MULTI`), `DataType` (`STRING`/`NUMBER`/`DATE`), `MaxLength` (int?),
   `EnabledForVariations` (bool), `Values` (`IReadOnlyList<string>`, lấy `aspectValues[].localizedValue`, giữ tối đa **300** giá
   trị/aspect để payload không phình), `ValuesTruncated` (bool khi eBay còn nhiều hơn). Giữ `Name/Required/Recommended` để code cũ
   không vỡ. `GetCategoryAspectsAsync` đọc đủ các trường trên, thứ tự giữ nguyên theo eBay (eBay đã xếp theo độ phổ biến).
2. `IEbaySellClient` thêm `Task<string?> GetCategoryTreeVersionAsync(string accessToken, string marketplaceId, CancellationToken ct)`
   gọi `/commerce/taxonomy/v1/get_default_category_tree_id?marketplace_id=…` (trả `categoryTreeVersion`), null khi lỗi.
3. Service mới `Features/Ebay/EbayTaxonomyService.cs`:
   - `GetAspectsAsync(marketplaceId, categoryId, ct)` và `SuggestCategoriesAsync(marketplaceId, q, ct)` dùng
     **application token** (`IEbayAuthClient.GetApplicationTokenAsync`), **không cần chọn shop**. Nếu eBay từ chối application
     token (401/403) thì rơi về token của shop Active mới nhất mà actor được thấy, và ghi warning trong kết quả; không có shop
     thì trả `aspects: []` + warning "Chưa lấy được aspect từ eBay…" (**không** bịa danh sách).
   - Cache: bảng mới `EbayCategoryAspectCache` (`MarketplaceId`, `CategoryId` — khoá chính ghép, `CategoryTreeVersion` string?,
     `PayloadJson` text, `FetchedAt`). TTL **7 ngày**; `categoryTreeVersion` đổi → coi như hết hạn. Migration
     `AddEbayCategoryAspectCache`. Tham số `?refresh=true` (TeamAdmin/SystemAdmin) buộc gọi lại eBay. Ghi log một dòng khi gọi
     thật để đếm được số lần gọi eBay.
4. Endpoint mới `GET /api/ebay/category-aspects?marketplaceId=&categoryId=` (controller mới `Features/Ebay/EbayTaxonomyController.cs`,
   `[Route("api/ebay")]`, mọi user đã đăng nhập, `EnsureCanOperate` **không** bắt buộc vì kế toán chỉ xem) trả
   `{ marketplaceId, categoryId, categoryName, categoryPath, leaf, categoryTreeVersion, fetchedAt, fromCache, aspects[], warnings[] }`.
   `categoryId` rỗng hoặc không phải danh mục lá → 400 `validation_error` field `categoryId` với câu tiếng Việt.
5. Endpoint mới `GET /api/ebay/category-suggestions?marketplaceId=&q=` (không cần `accountId`, dùng application token) —
   giữ nguyên endpoint cũ theo shop để `BulkPushPanel`/`TemplatesPage` không vỡ.
6. `Product` thêm `CategoryId` (string?, maxLength 40) và `MarketplaceId` (string, maxLength 20, mặc định `"EBAY_US"`);
   migration `AddProductCategory`. `ProductDto`/`SaveProductRequest` thêm `categoryId`, `marketplaceId` (null = giữ nguyên).
   `ListingService.ResolveCategoryAsync` (`ListingService.cs:782-801`) đổi thứ tự ưu tiên thành
   `target.CategoryId` → `request.CategoryId` → **`product.CategoryId`** → `template.DefaultCategoryId`.
   `AiSuggestionService.SuggestAspectsAsync` lấy `request.CategoryId`, rỗng thì dùng `product.CategoryId` trước khi báo lỗi,
   và lấy aspect qua `EbayTaxonomyService` (bỏ đoạn tự mượn token shop ở `AiSuggestionService.cs:91-115`, giữ nguyên hành vi
   "không có aspect thì cảnh báo" nhưng **bỏ** `DefaultAspects()` bịa Brand/Type/Color/Material).
7. `ProductAspect` thêm `Source` (string, maxLength 16, mặc định `"user"`; giá trị: `crawl` | `map` | `ai` | `user`) và
   `SortOrder` (int, mặc định 0) — cùng migration `AddProductCategory`. Import đặt `crawl` (`SourceProductService.cs:239-247,388-396`),
   `ApplyAiAsync` đặt `ai`, lưu tay đặt `user`. `ProductService.SaveAsync` (`ProductService.cs:252-289`) đang xoá-ghi lại: giữ
   `Source` cũ khi tên + giá trị không đổi, đổi giá trị thì thành `user`.

**Giao diện.** Không đổi trong task này (E3 mới dùng). Không thêm màn hình mới.

**Test (viết đỏ trước).** `tests/EbayManager.Api.Tests/CategoryAspectsCacheTests.cs`:
- Parser: nạp JSON mẫu `get_item_aspects_for_category` (viết tay trong test, có `aspectValues`, `aspectMode: SELECTION_ONLY`,
  `itemToAspectCardinality: MULTI`, `aspectMaxLength`) → `CategoryAspect` ra đủ `Values/Mode/Cardinality/MaxLength`; aspect có
  301 giá trị → `Values.Count == 300 && ValuesTruncated`.
- Cache: gọi endpoint 2 lần cho cùng `marketplaceId+categoryId` → fake client chỉ bị gọi **1** lần, lần 2 `fromCache = true`;
  `refresh=true` gọi lại; `categoryTreeVersion` khác → gọi lại.
- Không cần shop: team **không có** `EbayAccount` nào vẫn nhận được aspects (application token qua `FakeEbayAuthClient`).
- `categoryId=9999` (fake = danh mục cha) → 400 field `categoryId`.
- `Product.CategoryId` lưu được qua `PUT /api/products/{id}`, và `POST /api/listings` không truyền category thì listing lấy
  `product.CategoryId` (bổ sung ca vào `ListingSetupTests.cs` nếu hợp lý hơn).
- Cách ly team: nhân viên team B không đọc được product team A (giữ như cũ).
Mở rộng `FakeEbaySellClient.cs:160-191` để trả metadata mới; **không** đổi kỳ vọng của `AiSuggestionTests.cs` ngoài phần bịa
`DefaultAspects` đã bỏ.

**Tiêu chí nghiệm thu.** Migration chạy trên DB có sẵn (cột mới nullable/có default); DTO cũ không đổi tên; suite backend xanh;
gọi endpoint aspects 10 lần cho cùng danh mục chỉ sinh **1** lần gọi eBay; không có secret/token nào lọt vào log hay response;
eBay vẫn là Sandbox.

---

## E2 — Ánh xạ tự động item specifics nguồn → aspect eBay (ưu tiên cao) — Codex code · AI review — ✅ Codex xong (f8eebc9), ghép main 89a7fda

**Vấn đề.** Tên thuộc tính của Walmart/Amazon/AliExpress/Zoro/Staples/Etsy không trùng tên aspect eBay, kèm rất nhiều rác.
Người dùng đang phải tự gõ lại từng ô. AI (đang là heuristic) không được phép đoán những thứ này.

**Logic** (thư mục mới `src/EbayManager.Api/Features/Products/Aspects/`, thuần hàm để test nhanh, **không** gọi mạng):
1. `AspectNameNormalizer`: chuẩn hoá tên để so khớp — bỏ dấu, lowercase, bỏ ký tự không phải chữ/số, gộp khoảng trắng
   ("Book format" → `bookformat`).
2. `AspectSynonyms`: bảng đồng nghĩa `tên nguồn (đã chuẩn hoá) → tên aspect eBay`, chia theo nguồn (`Walmart`, `Amazon`,
   `AliExpress`, `Zoro`, `Staples`, `Etsy`, `*` dùng chung). Tối thiểu phải có: `book format|format` → `Format`,
   `series title|book series` → `Book Series`, `publication date|publication year` → `Publication Year`,
   `publisher` → `Publisher`, `language` → `Language`, `genre|subject` → `Topic`/`Genre` (theo aspect thật của danh mục),
   `author|contributor` → `Author`, `number of pages|page count` → `Number of Pages`, `brand|brand name` → `Brand`,
   `manufacturer part number|item model number|model` → `MPN`, `upc|gtin` → `UPC`, `ean` → `EAN`, `color|colour` → `Color`,
   `material|fabric type` → `Material`, `size` → `Size`. **Chỉ giữ ánh xạ chắc chắn**; không rõ thì để "Chưa ghép".
   Ghi chú tiếng Việt ngay trên bảng: vì sao có dòng đó (ví dụ sách Walmart để tác giả ở `Brand`).
3. `AspectValueCleaner` — bỏ rác, chạy trước khi ghép:
   - Giá trị rỗng, `0`, `0.0`, `N`, `No`, `None`, `N/A`, `Does not apply`, `Unknown`, hoặc dạng số 0 kèm đơn vị (`0 min`,
     `0 oz`, `0 lb`, `0 in`) → bỏ.
   - Cắt khoảng trắng thừa, bỏ giá trị dài hơn `MaxLength` của aspect (cắt và ghi warning, không im lặng).
   - Chuẩn hoá riêng: `Publication Year` lấy 4 chữ số năm từ mọi dạng ngày (`October, 2024` → `2024`, `2024-10-15` → `2024`);
     `Format` map `Hardcover/Hardback` → `Hardcover`, `Paperback/Softcover` → `Paperback`; `Language` giữ nguyên tiếng Anh.
   - `Is collectible=N`, `Number in series=0`, `Recording time=0 min`, `Assembled product weight=0.65 oz` → **bỏ hết**
     (ba cái đầu là rác; cái cuối không có aspect eBay tương ứng nên rơi vào "Chưa ghép", không bịa).
4. `IdentifierExtractor`: rút **ISBN** (10/13 số, chấp nhận dấu gạch, kiểm checksum ISBN-13), **UPC** (12), **EAN** (13),
   **MPN**, **Brand** từ: item specifics nguồn → `SourceProduct.SourceUrl` → `SourceProduct.Title` → `Description`.
   Với ví dụ Walmart, URL `…-9780063399785` phải ra `ISBN=9780063399785`. Không hợp lệ checksum → không lấy.
5. `AspectMapper.Map(sourceName, sourceSpecifics, aspects, identifiers)` trả
   `{ Mapped: [{ AspectName, Value, FromName, Confidence }], Unmapped: [{ Name, Value, Reason }], Dropped: [{ Name, Value, Reason }] }`:
   - Chỉ sinh ô cho aspect **có thật trong danh mục** (danh sách từ E1).
   - `Mode = SELECTION_ONLY`: giá trị phải khớp `Values` (so không phân biệt hoa thường, bỏ khoảng trắng); không khớp → đẩy
     sang `Unmapped` với lý do "Giá trị không nằm trong danh sách eBay".
   - `Cardinality = SINGLE` mà nguồn có nhiều giá trị → lấy giá trị đầu, warning.
   - Không bao giờ tự ghi đè giá trị người dùng đã nhập (`ProductAspect.Source = "user"`).
6. Endpoint `POST /api/products/{id}/aspects/map` `{ marketplaceId?, categoryId? }` (mặc định lấy từ Product) trả
   `{ categoryId, aspects[] (metadata E1), mapped[], unmapped[], dropped[], missingRequired[], warnings[], label: "Đề xuất — chưa lưu" }`.
   **Không lưu gì** (giống các endpoint AI hiện có). Nguồn lấy từ `SourceProduct.ItemSpecificsJson` + `Product.Aspects` hiện có.
7. AI **chỉ bổ sung ô còn thiếu**: sau khi map xong, những aspect Required/Recommended còn trống mới đưa vào
   `IAiTextClient.SuggestAspectsAsync` (danh sách `RequiredAspects`/`RecommendedAspects` chỉ chứa ô trống) và đánh dấu
   `source = "ai"`. Giá trị do AI đề xuất **luôn chờ người duyệt**.

**Giao diện.** Không đổi trong task này (E3 dùng kết quả). Không thêm nút Publish/List.

**Test (viết đỏ trước).** `tests/EbayManager.Api.Tests/AspectMapperTests.cs` — fixture **Walmart sách "The Wicked Series Box Set"**
(chép nguyên 21 thuộc tính vào test, URL chứa `9780063399785`, danh mục sách với aspects Author/Book Title/Language/ISBN/Format/
Publication Year/Book Series/Publisher/Topic):
- Ra đúng `Author=Gregory Maguire`, `Format=Hardcover`, `Publication Year=2024`, `Book Series=Wicked Years`,
  `Publisher=HarperCollins Publishers`, `Language=English`, `ISBN=9780063399785`.
- **Không** có `Recording time`, `Number in series`, `Is collectible` trong `Mapped` (nằm ở `Dropped` kèm lý do).
- `Assembled product weight=0.65 oz` nằm ở `Unmapped` (không có aspect tương ứng), **không** bị nhét bừa vào ô khác.
- `Book Title` lấy từ tiêu đề sản phẩm, không lấy nguyên chuỗi Walmart có "(Hardcover)".
- Aspect `SELECTION_ONLY` với `Values = ["Hardcover","Paperback"]`: nguồn `Book format=Board book` → `Unmapped`.
- Aspect `MULTI`: nguồn `Genre=Literature & Fiction, Fantasy` → 2 giá trị.
- ISBN-13 sai checksum trong URL → không có ô ISBN (thà trống còn hơn sai).
- Fixture thứ hai (Amazon áo thun, lấy ý từ `extension/src/extract.test.ts:628`): `Item model number` → `MPN`,
  `Fabric type` → `Material`, `Department` → `Department` nếu danh mục có, `ASIN` → `Unmapped`.
- Endpoint `POST /api/products/{id}/aspects/map` **không** thay đổi bản ghi nào (đếm `ProductAspects` trước/sau bằng nhau).
- Ô người dùng đã nhập tay không bị ghi đè.

**Tiêu chí nghiệm thu.** Suite backend xanh; mapper là hàm thuần, không gọi mạng, chạy được với danh mục bất kỳ; không có
trường hợp nào bịa giá trị (mọi giá trị trả về đều truy được về `FromName` của nguồn hoặc mã rút từ URL/tiêu đề);
`AspectSynonyms` có chú thích tiếng Việt cho từng nhóm nguồn.

---

## E3 — Giao diện item specifics giống form listing eBay (ưu tiên cao) — Codex code · AI review · Minsu duyệt UI — ✅ Codex xong (2f5fe74), ghép main 68afe00; Minsu duyệt UI trên manusops.com: chưa

**Vấn đề.** `ProductDetailPage.tsx:421` là một textarea "Tên=Giá trị"; ô "Category ID để AI đề xuất" (dòng 423) không được lưu;
người dùng không biết eBay đòi ô nào, ô nào chỉ được chọn trong danh sách, ô nào cho nhiều giá trị.

**Giao diện** (`frontend/src/pages/ProductDetailPage.tsx` + `ProductDetailPage.css`, tách component mới
`frontend/src/components/ItemSpecificsForm.tsx` + `.css` để test riêng; dropdown dùng `AppSelect` (`showSearch`), **không thêm thư viện**):
1. Khối "Item specifics theo danh mục eBay" thay khối cũ:
   - Hàng đầu: **Danh mục eBay** — hiện `categoryId + đường dẫn`, nút "Gợi ý danh mục theo tiêu đề" gọi
     `GET /api/ebay/category-suggestions` (E1, không cần chọn shop), nút "Đổi danh mục". Danh mục lưu vào `Product.CategoryId`
     cùng nút **Lưu thay đổi** hiện có (không tự lưu).
   - Chưa có danh mục → `EmptyState` "Chọn danh mục eBay để hiện đúng các ô thuộc tính", không hiện ô nào.
2. Ba nhóm, đúng thứ tự eBay trả về: **Bắt buộc** · **Nên điền** · **Tuỳ chọn** (nhóm tuỳ chọn gập lại, mặc định đóng, hiện
   "Hiện thêm N ô"). Mỗi ô:
   - `Mode = SELECTION_ONLY` → `AppSelect` có tìm kiếm, chỉ chọn trong `Values`.
   - `FREE_TEXT` → `AppSelect` gợi ý + cho nhập tự do (ô nhập kèm `datalist` nếu đơn giản hơn; miễn là gõ được giá trị lạ).
   - `Cardinality = MULTI` → chọn/nhập nhiều giá trị, hiện thành chip có nút ×.
   - Nhãn phụ: "Bắt buộc" (đỏ nhạt), "eBay gợi ý", `MaxLength` khi gần chạm, và **nguồn giá trị**: `Từ crawl` · `Đã ghép` ·
     `AI đề xuất` · `Bạn nhập` (badge nhỏ, đúng `ProductAspect.Source` của E1/E2).
3. Nút "Ghép tự động từ dữ liệu nguồn" gọi `POST /api/products/{id}/aspects/map` (E2): điền các ô trống, **không** đè ô người
   dùng đã sửa, và mở bảng kết quả "Đã ghép N · Chưa ghép M · Bỏ K" — mọi thứ vẫn là **đề xuất chưa lưu** cho tới khi bấm Lưu.
4. Khối **"Chưa ghép"**: liệt kê thuộc tính nguồn không map được (tên + giá trị + lý do), mỗi dòng có `AppSelect` "Đưa vào ô…"
   (chọn aspect của danh mục) và nút "Bỏ qua". Không kéo-thả (không thêm thư viện), chỉ chọn rồi bấm.
5. Cảnh báo: thiếu ô **Bắt buộc** → `Banner` cảnh báo liệt kê tên ô, kèm câu "eBay sẽ chặn khi đăng". Không chặn nút Lưu.
6. Giữ **chế độ xem dạng văn bản**: nút "Xem dạng văn bản (Tên=Giá trị)" mở đúng textarea cũ, sửa ở đó vẫn lưu được — dành cho
   người quen cách cũ và để không mất dữ liệu khi danh mục chưa chọn.
7. Nút AI cũ ("AI đề xuất item specifics") giữ nguyên nhưng dùng `Product.CategoryId` thay cho ô ID gõ tay; bỏ ô
   "Category ID để AI đề xuất" (dòng 423) vì đã có ô danh mục thật.
8. Kế toán (`canOperate === false`) chỉ xem; mọi chữ tiếng Việt; giữ thanh `pd-save-bar` và cờ "Có thay đổi chưa lưu" (`dirty`)
   phải nhận ra thay đổi ở item specifics và danh mục.

**Logic frontend.** `types.ts` thêm `CategoryAspectMeta` (`name, required, recommended, mode, cardinality, dataType, maxLength,
values[], valuesTruncated`) và `Product.categoryId/marketplaceId`, `aspects[].source`. Lưu vẫn qua `PUT /api/products/{id}` với
`aspects: { name, value, source }[]` (MULTI = nhiều dòng cùng `name`, backend E1 đã nhận nhiều dòng trùng tên).

**Test (viết đỏ trước).** `frontend/src/components/ItemSpecificsForm.test.tsx` (mẫu theo `ProductsPage.test.tsx`, mock `apiFetch`):
- Danh mục sách giả lập → hiện đúng 4 ô nhóm Bắt buộc (Author, Book Title, Language, ISBN) và nhóm Tuỳ chọn gập lại.
- Aspect `SELECTION_ONLY` không cho lưu giá trị ngoài danh sách; aspect `FREE_TEXT` gõ được giá trị lạ.
- Aspect `MULTI` thêm được 2 giá trị và xoá được 1.
- Bấm "Ghép tự động" với payload map giả (fixture Walmart của E2) → các ô Author/Format/Publication Year/Book Series được điền,
  badge "Đã ghép", và `Recording time` **không** xuất hiện; `Assembled product weight` nằm ở khối "Chưa ghép".
- Thiếu ô bắt buộc → hiện Banner cảnh báo có tên ô.
- Nút "Xem dạng văn bản" hiện textarea với đúng các cặp đang có.

**Tiêu chí nghiệm thu.** `npm run lint && npx tsc -b && npm test -- --run && npm run build` xanh; không thêm dependency mới
(`package.json` không đổi); trang chạy được khi chưa chọn danh mục và khi eBay không trả aspect (hiện thông báo, không trắng trang);
Minsu duyệt giao diện trên manusops.com với sản phẩm Walmart thật trước khi ghép.

---

## E4 — Cổng chặn thiếu aspect bắt buộc khi tạo/đăng listing (ưu tiên vừa, làm sau E1–E3) — Codex code · AI review — ✅ Codex xong (81c3589, chạy song song với E2/E3), ghép main 9274c38

**Vấn đề.** `ListingService.cs:645-651` chỉ báo thiếu aspect ở bước `check` (ngay trước khi đăng), lúc đó nhân viên đã tạo hàng
loạt nháp rồi. Bulk listing cũng chưa dùng `Product.CategoryId`.

**Logic.**
1. `PrecheckAsync`/`PairRejection` (`ListingService.cs:134-185`) thêm hai outcome, **không chặn cả đợt**, chỉ tô màu:
   - `NoCategory` — product và target và template đều không có danh mục.
   - `MissingAspects` — thiếu aspect bắt buộc của danh mục sẽ dùng (đọc qua `EbayTaxonomyService` của E1, **có cache**, gộp theo
     `marketplaceId+categoryId` để không gọi eBay cho từng cặp). Thông điệp liệt kê tối đa 5 tên ô còn thiếu.
2. `BulkCreateAsync` dùng thứ tự ưu tiên danh mục đã sửa ở E1 (có `product.CategoryId`), và ghi `categoryId` thực dùng vào
   `BulkCreateResultItem` (đã có sẵn từ L3).
3. `CheckAsync` giữ nguyên thông điệp nhưng thêm tên ô còn thiếu **theo thứ tự eBay** và câu hướng dẫn "Mở sản phẩm → khối
   Item specifics".
4. **Không** đổi `ProductEnrichmentState.CanCreateListing` (giữ cổng ảnh/AI như cũ) — thiếu aspect chỉ cảnh báo ở precheck/check,
   để không khoá kho sản phẩm cũ đang chạy.

**Giao diện.** `components/BulkPushPanel.tsx`: ô kết quả precheck thêm hai màu (vàng `MissingAspects`, đỏ nhạt `NoCategory`) kèm
tooltip tên ô thiếu; nút "Tạo N bản nháp" **vẫn bật** với `MissingAspects` (chỉ là nháp) nhưng có dòng nhắc
"P sản phẩm còn thiếu thuộc tính bắt buộc — sẽ không đăng được cho tới khi bổ sung".

**Test (viết đỏ trước).** `tests/EbayManager.Api.Tests/ListingAspectGateTests.cs`:
- Product có danh mục nhưng thiếu `Author` → precheck trả `MissingAspects` kèm tên ô; product đủ aspect → `Ok`.
- Product không có danh mục nào (kể cả template) → `NoCategory`.
- 3 product × 2 shop cùng danh mục → fake eBay chỉ bị hỏi aspect **1** lần (chứng minh cache E1 dùng đúng).
- Tạo bulk vẫn ra `Draft` và vẫn `Created` khi chỉ thiếu aspect.

**Tiêu chí nghiệm thu.** Suite xanh; không thêm lần gọi eBay nào cho mỗi cặp; listing tạo ra vẫn `Draft`, không có nút/đường
nào tự Publish; thông điệp tiếng Việt, nêu đúng tên ô eBay (giữ tên tiếng Anh của aspect).

---

## Thứ tự và bàn giao

**Kết quả 2026-09-14:** E1 ghép + deploy riêng; E2/E3/E4 chạy song song ở ba worktree rồi ghép một lượt (E2 → E4 → E3), xung đột duy nhất ở `FakeEbaySellClient.cs` (gộp tay). Sau ghép: backend 372/372, frontend 144/144. Deploy chung release sau E4.


| Task | Ai làm | Model | Review | Ghi chú |
|---|---|---|---|---|
| E1 Metadata aspect + cache + `Product.CategoryId` | Codex | GPT-5 Codex | AI Fable | Có 2 migration (`AddEbayCategoryAspectCache`, `AddProductCategory`) — deploy cần backup DB |
| E2 `AspectMapper` nguồn → aspect eBay | Codex | GPT-5 Codex | AI Fable | Phụ thuộc E1 (metadata aspect) |
| E3 Form item specifics giống eBay | Codex | GPT-5 Codex | AI Fable + Minsu duyệt UI | Phụ thuộc E1 + E2 |
| E4 Cổng thiếu aspect ở precheck/check | Codex | GPT-5 Codex | AI Fable | Làm sau cùng, không đổi cổng ảnh/AI |

Mỗi task nộp kèm: danh sách file sửa, số test trước/sau, ảnh chụp giao diện (E3, E4), và ghi rõ **không** thêm nút
Publish/List tự động, **không** đụng `.env`/secret/eBay Production.

---

## Prompt dán cho Codex

**E1**
```
Repo Ebay-Manager-Grok. Làm task E1 trong CODEX-TASKS-20260914-ITEM-SPECIFICS.md, chỉ E1, nhánh codex/E1-category-aspects-metadata.
Đọc trước AGENTS.md và mục "Hiện trạng đã kiểm" của file đề bài.
Mở rộng CategoryAspect (Values, Mode, Cardinality, DataType, MaxLength, Usage, EnabledForVariations) trong
Integrations/Ebay/EbaySellModels.cs + EbaySellClient.GetCategoryAspectsAsync; thêm GetCategoryTreeVersionAsync;
thêm Features/Ebay/EbayTaxonomyService.cs dùng IEbayAuthClient.GetApplicationTokenAsync (KHÔNG cần token shop) với cache ở bảng
mới EbayCategoryAspectCache (TTL 7 ngày, khoá marketplaceId+categoryId, hết hạn khi categoryTreeVersion đổi);
endpoint GET /api/ebay/category-aspects và GET /api/ebay/category-suggestions; thêm Product.CategoryId/MarketplaceId và
ProductAspect.Source/SortOrder (migration AddEbayCategoryAspectCache + AddProductCategory); ResolveCategoryAsync ưu tiên
product.CategoryId trước template; bỏ DefaultAspects() bịa trong AiSuggestionService.
Viết test đỏ trước ở tests/EbayManager.Api.Tests/CategoryAspectsCacheTests.cs theo đúng các ca trong đề bài (gọi 2 lần chỉ 1 lần
hỏi eBay, team không có shop vẫn lấy được aspect, categoryId=9999 → 400).
Không sửa giao diện, không thêm thư viện, không đụng .env/secret, eBay giữ Sandbox, chú thích code tiếng Việt nói vì sao.
Chạy: dotnet test EbayManager.slnx --no-restore; và cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build.
```

**E2**
```
Repo Ebay-Manager-Grok. Làm task E2 trong CODEX-TASKS-20260914-ITEM-SPECIFICS.md, chỉ E2, nhánh codex/E2-aspect-mapper.
Cần E1 đã ghép. Thêm src/EbayManager.Api/Features/Products/Aspects/ với AspectNameNormalizer, AspectSynonyms (bảng đồng nghĩa
theo nguồn Walmart/Amazon/AliExpress/Zoro/Staples/Etsy + dùng chung), AspectValueCleaner (bỏ rác 0 / N / "0 min" / Does not apply,
đổi ngày thành năm), IdentifierExtractor (ISBN/UPC/EAN/MPN/Brand, có kiểm checksum ISBN-13, đọc cả SourceUrl và Title),
AspectMapper trả Mapped/Unmapped/Dropped; endpoint POST /api/products/{id}/aspects/map KHÔNG lưu gì; AI chỉ được hỏi cho các ô
còn trống và mọi đề xuất chờ người duyệt.
Viết test đỏ trước ở tests/EbayManager.Api.Tests/AspectMapperTests.cs với fixture Walmart sách "The Wicked Series Box Set"
(21 thuộc tính, URL chứa 9780063399785): phải ra Author=Gregory Maguire, Format=Hardcover, Publication Year=2024,
Book Series=Wicked Years, Language=English, Publisher=HarperCollins Publishers, ISBN=9780063399785; Recording time / Number in series /
Is collectible nằm ở Dropped; Assembled product weight nằm ở Unmapped. Thêm ca SELECTION_ONLY không khớp, ca MULTI, ca ISBN sai checksum.
Tuyệt đối không bịa giá trị. Không sửa giao diện, không thêm thư viện, không đụng .env/secret. Chạy đủ hai lệnh test chuẩn.
```

**E3**
```
Repo Ebay-Manager-Grok. Làm task E3 trong CODEX-TASKS-20260914-ITEM-SPECIFICS.md, chỉ E3, nhánh codex/E3-item-specifics-form.
Cần E1 + E2 đã ghép. Thay textarea "Item specifics (Tên=Giá trị)" ở frontend/src/pages/ProductDetailPage.tsx bằng component mới
frontend/src/components/ItemSpecificsForm.tsx: chọn danh mục eBay (gợi ý theo tiêu đề, lưu vào Product.CategoryId), ba nhóm
Bắt buộc / Nên điền / Tuỳ chọn theo thứ tự eBay trả về, mỗi ô là AppSelect có tìm kiếm (SELECTION_ONLY chỉ chọn, FREE_TEXT nhập
được tự do), MULTI hiện chip nhiều giá trị, badge nguồn giá trị (Từ crawl / Đã ghép / AI đề xuất / Bạn nhập), nút "Ghép tự động
từ dữ liệu nguồn" gọi POST /api/products/{id}/aspects/map, khối "Chưa ghép" cho chọn ô đích hoặc bỏ qua, Banner cảnh báo khi
thiếu ô bắt buộc, và giữ nút "Xem dạng văn bản (Tên=Giá trị)".
Dùng antd Select qua components/AppSelect.tsx, KHÔNG thêm thư viện, package.json không được đổi. Chữ tiếng Việt.
Viết test đỏ trước ở frontend/src/components/ItemSpecificsForm.test.tsx theo các ca trong đề bài.
Chạy: cd frontend && npm run lint && npx tsc -b && npm test -- --run && npm run build; và dotnet test EbayManager.slnx --no-restore.
Gửi kèm ảnh chụp giao diện. Không thêm nút Publish/List.
```

**E4**
```
Repo Ebay-Manager-Grok. Làm task E4 trong CODEX-TASKS-20260914-ITEM-SPECIFICS.md, chỉ E4, nhánh codex/E4-listing-aspect-gate.
Cần E1–E3 đã ghép. Thêm outcome NoCategory và MissingAspects vào ListingService.PrecheckAsync/PairRejection (đọc aspect qua
EbayTaxonomyService có cache, gộp theo marketplaceId+categoryId để không gọi eBay cho từng cặp), BulkCreateAsync dùng
product.CategoryId, CheckAsync liệt kê tên ô thiếu theo thứ tự eBay; BulkPushPanel tô vàng MissingAspects, đỏ nhạt NoCategory,
vẫn cho tạo nháp nhưng có dòng nhắc. KHÔNG đổi ProductEnrichmentState.CanCreateListing.
Viết test đỏ trước ở tests/EbayManager.Api.Tests/ListingAspectGateTests.cs (thiếu Author → MissingAspects; không danh mục →
NoCategory; 3 product × 2 shop cùng danh mục chỉ hỏi eBay 1 lần; bulk vẫn tạo Draft).
Không tự Publish/List, không đụng .env/secret, eBay giữ Sandbox. Chạy đủ hai lệnh test chuẩn.
```
