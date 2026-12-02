"use strict";
(() => {
  // src/connection.ts
  function normalizeToolUrl(input) {
    const raw = input.trim();
    if (!raw) return null;
    let url;
    try {
      url = new URL(/^[a-z]+:\/\//i.test(raw) ? raw : `https://${raw}`);
    } catch {
      return null;
    }
    const local = url.hostname === "localhost" || url.hostname === "127.0.0.1";
    if (url.protocol !== "https:" && !(local && url.protocol === "http:")) return null;
    return url.origin;
  }
  var ERROR_TEXT = {
    invalid_api_key: "Kh\xF3a crawl sai ho\u1EB7c \u0111\xE3 b\u1ECB thu h\u1ED3i. T\u1EA1o kh\xF3a m\u1EDBi trong C\xE0i \u0111\u1EB7t ManusOps (emk_live_...) ho\u1EB7c Tool l\u1EA5y d\u1EEF li\u1EC7u \u2192 C\xE0i \u0111\u1EB7t (csvk_...).",
    records_required: "Trang n\xE0y kh\xF4ng c\xF3 d\u1EEF li\u1EC7u s\u1EA3n ph\u1EA9m \u0111\u1EC3 g\u1EEDi.",
    invalid_records: "D\u1EEF li\u1EC7u \u0111\u1ECDc \u0111\u01B0\u1EE3c kh\xF4ng \u0111\xFAng m\u1EABu.",
    invalid_products: "D\u1EEF li\u1EC7u \u0111\u1ECDc \u0111\u01B0\u1EE3c kh\xF4ng \u0111\xFAng m\u1EABu.",
    body_too_large: "S\u1EA3n ph\u1EA9m qu\xE1 l\u1EDBn \u0111\u1EC3 g\u1EEDi m\u1ED9t l\u1EA7n.",
    too_many_records: "G\u1EEDi qu\xE1 nhi\u1EC1u s\u1EA3n ph\u1EA9m m\u1ED9t l\u1EA7n.",
    has_real_data: "Tool \u0111ang c\xF3 d\u1EEF li\u1EC7u th\u1EADt, kh\xF4ng ghi \u0111\xE8 \u0111\u01B0\u1EE3c.",
    server_error: "M\xE1y ch\u1EE7 g\u1EB7p l\u1ED7i. Th\u1EED l\u1EA1i sau."
  };
  // src/popup.ts
  var $ = (id) => document.getElementById(id);
  var aiCrawlBtn = $("aiCrawl");
  var aiCrawlLabel = $("aiCrawlLabel");
  var statusBox = $("status");
  var crawledWrap = $("crawledWrap");
  var crawledList = $("crawledList");
  var openDropship = $("openDropship");
  var openTool = $("openTool");
  var settingsForm = $("settings");
  var openSettings = $("openSettings");
  var toolUrlInput = $("toolUrl");
  var apiKeyInput = $("apiKey");
  var settingsError = $("settingsError");
  var saveBtn = $("save");
  var dot = $("connectionDot");
  var connectionText = $("connectionText");
  var settings = { toolUrl: "", apiKey: "" };
  var ApiError = class extends Error {
    constructor(code) {
      super(code);
      this.code = code;
    }
  };
  function showStatus(text, tone) {
    statusBox.textContent = text;
    statusBox.className = `status ${tone}`;
    statusBox.hidden = false;
  }
  function setConnection(state, text) {
    dot.className = `status-dot${state === "none" ? "" : ` ${state}`}`;
    connectionText.textContent = text;
  }
  function toggleSettings(open) {
    settingsForm.hidden = !open;
    openSettings.setAttribute("aria-expanded", String(open));
    if (open) toolUrlInput.focus();
  }
  // Timeout mặc định cho request ngắn (ping); extract-page (AI + eBay) được
  // gọi với timeout dài hơn. Không có timeout thì server treo = spinner quay mãi.
  var API_TIMEOUT_MS = 15e3;
  var EXTRACT_TIMEOUT_MS = 12e4;
  async function api(path, init2 = {}, timeoutMs = API_TIMEOUT_MS) {
    let res;
    try {
      res = await fetch(`${settings.toolUrl}/api/${path}`, {
        ...init2,
        signal: AbortSignal.timeout(timeoutMs),
        headers: { ...init2.body ? { "Content-Type": "application/json" } : {}, Authorization: `Bearer ${settings.apiKey}` }
      });
    } catch (error) {
      if (error?.name === "TimeoutError" || error?.name === "AbortError") throw new ApiError("timeout");
      throw new ApiError("network");
    }
    if (!(res.headers.get("Content-Type") || "").includes("application/json")) throw new ApiError("access_blocked");
    let data;
    try {
      data = await res.json();
    } catch {
      throw new ApiError("server_error");
    }
    if (!res.ok) throw new ApiError(data?.error || "server_error");
    return data;
  }
  function errorText(error) {
    if (error instanceof ApiError) {
      if (error.code === "network") return "Kh\xF4ng k\u1EBFt n\u1ED1i \u0111\u01B0\u1EE3c tool. Ki\u1EC3m tra \u0111\u1ECBa ch\u1EC9 tool v\xE0 m\u1EA1ng.";
      if (error.code === "timeout") return "Tool ph\u1EA3n h\u1ED3i qu\xE1 l\xE2u (timeout). Ki\u1EC3m tra tool c\xF2n ch\u1EA1y r\u1ED3i th\u1EED l\u1EA1i; s\u1EA3n ph\u1EA9m c\xF3 th\u1EC3 \u0111\xE3 \u0111\u01B0\u1EE3c l\u01B0u, xem l\u1EA1i trong tool.";
      if (error.code === "access_blocked") return "Tool ch\u1EB7n extension \u1EDF b\u01B0\u1EDBc \u0111\u0103ng nh\u1EADp. Ng\u01B0\u1EDDi qu\u1EA3n tr\u1ECB c\u1EA7n m\u1EDF \u0111\u01B0\u1EDDng /api/ingest/* (xem README).";
      return ERROR_TEXT[error.code] ?? `L\u1ED7i t\u1EEB tool: ${error.code}`;
    }
    return error instanceof Error ? error.message : "C\xF3 l\u1ED7i x\u1EA3y ra.";
  }
  var lastConnectionError = null;
  var resolvedToolPath = "/";
  async function checkConnection() {
    lastConnectionError = null;
    if (!settings.toolUrl || !settings.apiKey) {
      setConnection("none", "Ch\u01B0a c\u1EA5u h\xECnh \u0111\u1ECBa ch\u1EC9 tool v\xE0 kh\xF3a");
      return false;
    }
    try {
      const { name, toolPath } = await api("ingest/ping");
      resolvedToolPath = typeof toolPath === "string" && toolPath.startsWith("/") && !toolPath.startsWith("//") ? toolPath : "/";
      openTool.href = `${settings.toolUrl}${resolvedToolPath}`;
      setConnection("ok", `\u0110\xE3 k\u1EBFt n\u1ED1i, kh\xF3a: ${name}`);
      return true;
    } catch (error) {
      lastConnectionError = error;
      setConnection("error", errorText(error));
      return false;
    }
  }
  // ---- Bảng bên cạnh (v1.4.0): theo dõi tab đang xem ----
  // Side panel không đóng khi đổi tab/đổi trang. Mỗi lần tab đổi thì cập
  // nhật tên trang, hiện lại kết quả đã crawl của trang đó (nếu có). Lượt
  // crawl đang chạy vẫn chạy tiếp dù đã chuyển sang trang khác.
  var currentTab = null;
  var crawlingUrl = null;
  var resultsByUrl = new Map();
  function hostOf(url) {
    try { return new URL(url).hostname; } catch { return ""; }
  }
  async function refreshActiveTab() {
    let tab = null;
    try {
      [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    } catch { /* bỏ qua */ }
    const changed = (tab?.url ?? null) !== (currentTab?.url ?? null) || tab?.id !== currentTab?.id;
    currentTab = tab ?? null;
    $("pageHost").textContent = hostOf(currentTab?.url) || "Trang \u0111ang m\u1EDF";
    if (changed) renderForCurrentTab();
  }
  function renderForCurrentTab() {
    if (crawlingUrl) {
      aiCrawlLabel.textContent = currentTab?.url === crawlingUrl ? aiCrawlLabel.textContent : `Đang crawl ${hostOf(crawlingUrl)}...`;
      return;
    }
    const saved = currentTab?.url ? resultsByUrl.get(currentTab.url) : null;
    if (saved) {
      const result = saved.result;
      showStatus(saved.text, saved.tone);
      if (result) renderCrawledList(result); else crawledWrap.hidden = true;
      if (openDropship) {
        const syncedId = result?.dropshipProductId;
        openDropship.href = syncedId ? `${settings.toolUrl}/dropship/products/${encodeURIComponent(syncedId)}` : `${settings.toolUrl}/dropship/products`;
        openDropship.hidden = !(saved.openTool && syncedId);
      }
      openTool.hidden = !saved.openTool;
    } else {
      statusBox.hidden = true;
      crawledWrap.hidden = true;
      if (openDropship) openDropship.hidden = true;
      openTool.hidden = true;
    }
  }
  async function showPageHost() {
    await refreshActiveTab();
  }
  chrome.tabs.onActivated.addListener(() => { void refreshActiveTab(); });
  chrome.tabs.onUpdated.addListener((tabId, changeInfo) => {
    if (tabId === currentTab?.id && (changeInfo.url || changeInfo.status === "complete")) void refreshActiveTab();
  });
  chrome.windows?.onFocusChanged?.addListener(() => { void refreshActiveTab(); });
  // Quyền đọc trang theo từng website: bảng bên cạnh vẫn mở khi đổi tab nên
  // quyền activeTab (chỉ cấp cho tab lúc bấm icon) không đủ. Lần đầu crawl
  // một website, Chrome hỏi cho phép đọc site đó; các lần sau không hỏi nữa.
  async function ensureSiteAccess(url) {
    const origin = new URL(url).origin;
    const origins = [`${origin}/*`];
    if (await chrome.permissions.contains({ origins })) return;
    const granted = await chrome.permissions.request({ origins });
    if (!granted) throw new Error(`Cần cho phép extension đọc trang ${hostOf(url)} để crawl.`);
  }
  // ---- Danh sách "Đã cào được" (v9.3) ----
  // 1 danh sách gọn duy nhất sau khi crawl xong, thay cho các dòng trạng
  // thái rời rạc: tiêu đề, giá, ảnh, mô tả, chất liệu, kích thước, biến
  // thể, listing eBay khớp, đã bán (ước tính), người theo dõi, mã danh
  // mục. Trường nào chưa có thì ghi "chưa có", KHÔNG bịa.
  function crawledListItems(result) {
    const p = result.product ?? {};
    const ex = result.extracted ?? {};
    const enr = result.enrichment ?? null;
    const CUR_SYM = { USD: '$', GBP: '£', EUR: '€', VND: '₫', JPY: '¥', CAD: 'C$', AUD: 'A$', NZD: 'NZ$', INR: '₹', KRW: '₩' };
    const money = (n, cur) => {
      if (n == null || Number.isNaN(Number(n))) return null;
      const c = String(cur ?? '').toUpperCase();
      const sym = CUR_SYM[c] ?? (c ? `${c} ` : '$');
      if (c === 'VND' || c === 'JPY' || c === 'KRW') return `${sym}${Math.round(Number(n)).toLocaleString('en-US')}`;
      return `${sym}${Number(n).toFixed(2)}`;
    };

    const variants = p.variants ?? ex.variants ?? [];
    const currency = String(p.currency ?? ex.currency ?? variants[0]?.currency ?? 'USD').toUpperCase();
    const isAmazon = /^amazon/i.test(String(p.source_site ?? ''))
      || /(^|\.)amazon\.[a-z.]+$/i.test((() => { try { return new URL(p.source_url ?? '').hostname; } catch { return ''; } })());

    // Gộp đầy đủ tất cả thông số thật có trên sản phẩm (specs + attributes khác rỗng).
    const allSpecs = {};
    const addField = (k, v) => {
      const key = String(k ?? '').trim();
      const val = v == null ? '' : String(v).replace(/\s+/g, ' ').trim();
      if (!key || !val) return;
      const exists = Object.keys(allSpecs).some((ek) => ek.toLowerCase() === key.toLowerCase());
      if (!exists) allSpecs[key] = val;
    };
    for (const [k, v] of Object.entries(p.specs ?? {})) addField(k, v);
    for (const [k, v] of Object.entries(ex.specs ?? {})) addField(k, v);
    const attrLabels = {
      material: 'Material',
      dimensions: 'Dimensions',
      fit: 'Fit',
      care: 'Care instructions',
      country_of_origin: 'Country of Origin',
    };
    for (const [ak, label] of Object.entries(attrLabels)) {
      if (p.attributes?.[ak]) addField(label, p.attributes[ak]);
    }
    if (ex.material) addField('Material', ex.material);
    if (ex.dimensions) addField('Dimensions', ex.dimensions);

    const findSpec = (re) => {
      const key = Object.keys(allSpecs).find((k) => re.test(k));
      return key ? allSpecs[key] : '';
    };

    const title = String(p.title ?? ex.title ?? '').trim();
    const brand = String(p.brand ?? findSpec(/^brand$/i) ?? '').trim();
    const sourceId = String(p.source_product_id ?? '').trim();
    const breadcrumb = Array.isArray(p.breadcrumb) ? p.breadcrumb.filter(Boolean) : [];
    const priceNum = p.price ?? ex.price ?? null;
    const priceText = money(priceNum, currency);
    const compareAt = variants[0]?.compare_at_price ?? variants[0]?.compareAt ?? null;
    const compareText = (compareAt != null && priceNum != null && Number(compareAt) > Number(priceNum))
      ? money(compareAt, currency)
      : null;
    const images = p.images ?? ex.images ?? [];
    const r2Hosted = images.length > 0 && images.every((u) => /\.r2\.dev\//i.test(String(u)));
    const desc = String(p.description ?? ex.description ?? '').trim();
    const categoryId = String(p.edits?.ebayCategoryId ?? '').trim();
    const categoryName = String(p.edits?.ebayCategoryName ?? '').trim();
    const categoryPath = String(p.edits?.ebayCategoryPath ?? '').trim();

    // Chỉ hiển thị các trường CÓ THẬT trên sản phẩm này — không in "chưa có" hay trường không liên quan.
    const items = [];
    if (title) items.push({ label: 'Tiêu đề', value: title });
    if (brand) items.push({ label: 'Thương hiệu', value: brand });
    if (sourceId) items.push({ label: isAmazon ? 'ASIN' : 'Mã nguồn', value: sourceId });
    if (breadcrumb.length) items.push({ label: 'Danh mục nguồn', value: breadcrumb.join(' › ') });
    if (priceText) {
      items.push({
        label: 'Giá',
        value: isAmazon && currency !== 'USD'
          ? `${priceText} (${currency} — nên đổi Amazon sang USD)`
          : priceText,
      });
    }
    if (compareText) items.push({ label: 'Giá gốc', value: compareText });

    // Tình trạng tồn kho: chỉ hiện khi biết rõ (true/false), không báo sai khi null.
    const stockKnown = variants.filter((v) => typeof v?.in_stock === 'boolean');
    if (stockKnown.length > 0) {
      const inStockCount = stockKnown.filter((v) => v.in_stock === true).length;
      items.push({
        label: 'Tình trạng',
        value: inStockCount > 0
          ? (variants.length > 1 ? `Còn hàng (${inStockCount}/${variants.length} biến thể)` : 'Còn hàng')
          : 'Hết hàng',
      });
    }

    if (images.length > 0) {
      items.push({ label: 'Ảnh', value: `${images.length} ảnh${r2Hosted ? ' (Cloudflare R2)' : ''}` });
    }
    if (desc) {
      items.push({ label: 'Mô tả', value: `${desc.length.toLocaleString('vi-VN')} ký tự` });
    }
    if (categoryId) {
      items.push({
        label: 'Mã danh mục eBay',
        value: `${categoryId}${categoryName ? ` — ${categoryName}` : ''}${categoryPath ? ` (${categoryPath})` : ''}`,
      });
    }

    // Chỉ hiện mục Biến thể khi sản phẩm thực sự có nhiều biến thể hoặc có tùy chọn (Màu / Size / Style...).
    const realVariants = variants.filter((v) => Object.values(v?.options ?? {}).some(Boolean));
    if (variants.length > 1 || realVariants.length > 0) {
      const sourceList = realVariants.length ? realVariants : variants;
      const byDim = new Map();
      for (const v of sourceList) {
        for (const [k, val] of Object.entries(v.options ?? {})) {
          const text = String(val ?? '').trim();
          if (!text) continue;
          if (!byDim.has(k)) byDim.set(k, new Set());
          byDim.get(k).add(text);
        }
      }
      if (byDim.size > 0) {
        for (const [dimName, vals] of byDim.entries()) {
          const dimLabel = /^color$/i.test(dimName) ? 'Màu sắc' : /^size$/i.test(dimName) ? 'Kích cỡ' : dimName;
          items.push({ label: `${dimLabel} (${vals.size})`, value: [...vals].join(', ') });
        }
      }
      const vPrices = sourceList.map((v) => Number(v.price)).filter((n) => Number.isFinite(n) && n > 0);
      const minP = vPrices.length ? money(Math.min(...vPrices), currency) : null;
      const maxP = vPrices.length ? money(Math.max(...vPrices), currency) : null;
      const range = minP && maxP ? (minP === maxP ? minP : `${minP} – ${maxP}`) : null;
      const inStockTotal = sourceList.filter((v) => v.in_stock !== false).length;
      items.push({
        label: 'Tổng biến thể',
        value: `${sourceList.length} biến thể (${inStockTotal} còn hàng)${range ? ` · ${range}` : ''}`,
      });
    }

    // Hiển thị TẤT CẢ các thông số kỹ thuật thật có trên sản phẩm (mỗi thông số 1 dòng, không cắt bớt).
    const alreadyShown = new Set(['brand', 'asin']);
    for (const [key, val] of Object.entries(allSpecs)) {
      if (alreadyShown.has(key.toLowerCase())) continue;
      items.push({ label: key, value: val });
    }

    // Thông tin khớp eBay Browse: chỉ hiện khi có kết quả khớp thật.
    if (enr?.matched) {
      items.push({ label: 'Listing eBay khớp', value: enr.itemTitle ?? '—', url: p.ebayItemUrl ?? null });
      if (enr.sold != null) items.push({ label: 'Đã bán (eBay)', value: `~${enr.sold} (ước tính)` });
      if (enr.watchers != null) items.push({ label: 'Người theo dõi', value: String(enr.watchers) });
    }

    return items;
  }
  function renderCrawledList(result) {
    crawledList.innerHTML = '';
    for (const it of crawledListItems(result)) {
      const li = document.createElement('li');
      const strong = document.createElement('strong');
      strong.textContent = `${it.label}: `;
      li.appendChild(strong);
      if (it.url && /^https?:\/\//i.test(String(it.url))) {
        const a = document.createElement('a');
        a.href = it.url;
        a.target = '_blank';
        a.rel = 'noopener';
        a.textContent = it.value;
        li.appendChild(a);
      } else {
        li.appendChild(document.createTextNode(it.value));
      }
      crawledList.appendChild(li);
    }
    crawledWrap.hidden = false;
  }

  // ---- Crawl AI 1 trang (v9) ----
  // Doc du lieu tho cua trang (JSON-LD + bien the + text hien thi) roi
  // gui ve POST /api/ingest/extract-page bang khoa crawl de trich xuat.
  // Chua cau hinh tool thi giu ban copy local: luu du lieu trang
  // tho vao chrome.storage.local, cau hinh xong bam lai.
  // Trả về { text, tone, result, openTool } để bảng bên cạnh hiện lại đúng
  // kết quả khi người dùng quay về trang này sau khi đã chuyển tab.
  async function aiCrawl(tab) {
    if (!tab?.id || !tab.url || !/^https?:/.test(tab.url)) throw new Error("Hãy mở trang chi tiết sản phẩm rồi bấm lại.");
    await ensureSiteAccess(tab.url);
    aiCrawlLabel.textContent = "Đang đọc trang...";
    let read;
    try {
      await chrome.scripting.executeScript({ target: { tabId: tab.id }, files: ["dist/content.js"] });
      read = await chrome.tabs.sendMessage(tab.id, { type: "EXTRACT_AI_PAGE" });
    } catch {
      // Chrome báo lỗi tiếng Anh ("Cannot access contents of the page",
      // "Receiving end does not exist") với trang hệ thống/Web Store/PDF.
      throw new Error("Extension không đọc được trang này (trang hệ thống, Chrome Web Store, PDF hoặc trang chưa tải xong). Tải lại trang sản phẩm rồi bấm lại.");
    }
    if (!read?.ok || !read.page) throw new Error(read?.error || "Không đọc được trang này.");
    const page = read.page;
    if (!settings.toolUrl || !settings.apiKey) {
      const stored = await chrome.storage.local.get(["aiPagePending"]);
      const pending = (Array.isArray(stored.aiPagePending) ? stored.aiPagePending : []).filter((p) => p?.url !== page.url);
      pending.push({ ...page, savedAt: new Date().toISOString() });
      const kept = pending.slice(-MAX_PENDING_PAGES);
      await chrome.storage.local.set({ aiPagePending: kept });
      return {
        text: `Chưa cấu hình tool nên chưa AI trích xuất được — đã lưu bản local của "${page.title ?? page.url}" (${kept.length} trang chờ). Nhập địa chỉ tool + khóa crawl rồi bấm Lưu: các trang chờ sẽ tự gửi vào tool.`,
        tone: "info", result: { product: page, enrichment: null }, openTool: false,
      };
    }
    aiCrawlLabel.textContent = "Đang nhờ AI trích xuất...";
    const result = await api("ingest/extract-page", { method: "POST", body: JSON.stringify({ url: page.url, sourceSite: page.sourceSite, sourceProductId: page.sourceProductId, raw: page }) }, EXTRACT_TIMEOUT_MS);
    const ex = result.extracted ?? {};
    const warnings = (result.warnings ?? []).filter(Boolean);
    // v9.1: web tự tìm listing eBay khớp ngay sau khi lưu sản phẩm (Browse
    // API) — hiện luôn listing đã khớp + số đã bán (ước tính) + số người
    // theo dõi, không cần dán link hay dán số gì thêm.
    const enr = result.enrichment ?? null;
    let enrichText = "";
    if (enr?.matched) {
      enrichText = ` eBay: "${enr.itemTitle ?? ""}" — đã bán ~${enr.sold ?? "—"}, ${enr.watchers ?? "—"} người theo dõi (khớp ${Number(enr.score ?? 0).toFixed(2)}).`;
    } else if (enr?.warning) {
      enrichText = ` eBay: ${enr.warning}`;
    }
    const syncedNote = result.dropshipProductId ? " Đã chuyển vào Kho sản phẩm Dropship." : "";
    return {
      text: `Đã cào xong "${ex.title ?? page.title ?? ""}" — xem danh sách bên dưới.${syncedNote}${result.provider === "rule-based" ? " (dùng dữ liệu đọc trực tiếp; xem lý do ở phần lưu ý)" : ""}${warnings.length ? ` Lưu ý: ${warnings.slice(0, 3).join(" | ")}` : ""}${enrichText}`,
      tone: warnings.length || !enr?.matched ? "info" : "ok", result, openTool: true,
    };
  }
  aiCrawlBtn.addEventListener("click", async () => {
    if (aiCrawlBtn.disabled) return;
    const tab = currentTab;
    aiCrawlBtn.disabled = true;
    aiCrawlBtn.classList.add("loading");
    statusBox.hidden = true;
    crawledWrap.hidden = true;
    if (openDropship) openDropship.hidden = true;
    openTool.hidden = true;
    crawlingUrl = tab?.url ?? null;
    let outcome;
    try {
      outcome = await aiCrawl(tab);
    } catch (error) {
      outcome = { text: errorText(error), tone: "error", result: null, openTool: false };
    } finally {
      crawlingUrl = null;
      aiCrawlBtn.disabled = false;
      aiCrawlBtn.classList.remove("loading");
      aiCrawlLabel.textContent = "Crawl AI trang này";
    }
    if (tab?.url) resultsByUrl.set(tab.url, outcome);
    if (resultsByUrl.size > 30) resultsByUrl.delete(resultsByUrl.keys().next().value);
    openTool.href = `${settings.toolUrl}${resolvedToolPath}`;
    if (currentTab?.url === tab?.url) {
      renderForCurrentTab();
    } else {
      // Đã chuyển sang trang khác trong lúc crawl: báo kết quả, không đè trang mới.
      showStatus(`${outcome.tone === "error" ? "Crawl trang trước lỗi" : "Đã crawl xong trang trước"} (${hostOf(tab?.url)}): ${outcome.text} Quay lại tab đó để xem chi tiết.`, outcome.tone);
      crawledWrap.hidden = true;
    }
  });

  // v9.1: card "Lấy số đã bán trên eBay" (dán link tay) đã BỎ — web tự tìm
  // listing eBay khớp qua Browse API ngay sau "Crawl AI trang này" rồi
  // hiện số đã bán + người theo dõi trong popup (xem aiCrawl ở trên).
  // content.js vẫn giữ EXTRACT_EBAY_SOLD làm dự phòng khi Browse API không
  // trả số đã bán cho listing đó (đọc "X sold" công khai trên trang eBay).
  // Tối đa 20 trang chờ: mỗi trang kèm ~12.000 ký tự text + JSON-LD, giữ
  // chrome.storage.local (giới hạn 10MB) gọn.
  var MAX_PENDING_PAGES = 20;
  // Gửi các trang đã lưu local (lúc chưa cấu hình tool) vào tool sau khi kết
  // nối thành công. Trang gửi lỗi được giữ lại để lần sau gửi tiếp.
  async function flushPendingPages() {
    const stored = await chrome.storage.local.get(["aiPagePending"]);
    const pending = Array.isArray(stored.aiPagePending) ? stored.aiPagePending : [];
    if (!pending.length) return;
    const failed = [];
    let sent = 0;
    for (const page of pending) {
      showStatus(`Đang gửi trang đã lưu ${sent + failed.length + 1}/${pending.length}: "${page.title ?? page.url}"...`, "info");
      try {
        await api("ingest/extract-page", { method: "POST", body: JSON.stringify({ url: page.url, sourceSite: page.sourceSite, sourceProductId: page.sourceProductId, raw: page }) }, EXTRACT_TIMEOUT_MS);
        sent++;
      } catch (error) {
        failed.push(page);
        if (error instanceof ApiError && ["network", "timeout", "invalid_api_key", "access_blocked"].includes(error.code)) {
          failed.push(...pending.slice(pending.indexOf(page) + 1));
          break;
        }
      }
    }
    await chrome.storage.local.set({ aiPagePending: failed });
    showStatus(failed.length
      ? `Đã gửi ${sent}/${pending.length} trang đã lưu vào tool; còn ${failed.length} trang chờ (sẽ gửi lại lần sau khi bấm Lưu).`
      : `Đã gửi ${sent} trang đã lưu vào tool.`, failed.length ? "info" : "ok");
  }
  openSettings.addEventListener("click", () => toggleSettings(settingsForm.hidden));
  settingsForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    settingsError.hidden = true;
    toolUrlInput.removeAttribute("aria-invalid");
    apiKeyInput.removeAttribute("aria-invalid");
    const toolUrl = normalizeToolUrl(toolUrlInput.value);
    const apiKey = apiKeyInput.value.trim();
    const fail = (input, text) => {
      input.setAttribute("aria-invalid", "true");
      settingsError.textContent = text;
      settingsError.hidden = false;
      input.focus();
    };
    if (!toolUrl) return fail(toolUrlInput, "\u0110\u1ECBa ch\u1EC9 tool ph\u1EA3i l\xE0 https, v\xED d\u1EE5 https://csv.tencongty.com.");
    if (!apiKey.startsWith("csvk_") && !apiKey.startsWith("emk_live_")) return fail(apiKeyInput, "Kh\xF3a crawl b\u1EAFt \u0111\u1EA7u b\u1EB1ng emk_live_ (C\xE0i \u0111\u1EB7t ManusOps) ho\u1EB7c csvk_ (Tool l\u1EA5y d\u1EEF li\u1EC7u \u2192 C\xE0i \u0111\u1EB7t).");
    saveBtn.disabled = true;
    saveBtn.classList.add("loading");
    const previous = settings;
    try {
      const granted = await chrome.permissions.request({ origins: [`${toolUrl}/*`] });
      if (!granted) return fail(toolUrlInput, "C\u1EA7n cho ph\xE9p extension g\u1EEDi d\u1EEF li\u1EC7u t\u1EDBi \u0111\u1ECBa ch\u1EC9 tool n\xE0y.");
      settings = { toolUrl, apiKey };
      toolUrlInput.value = toolUrl;
      const ok = await checkConnection();
      if (!ok) {
        // Chỉ lưu cấu hình đã kiểm tra được; lỗi mạng/timeout là do địa chỉ tool.
        settings = previous;
        const code = lastConnectionError instanceof ApiError ? lastConnectionError.code : null;
        const field = code === "network" || code === "timeout" || code === "access_blocked" ? toolUrlInput : apiKeyInput;
        return fail(field, connectionText.textContent || "Kh\xF4ng k\u1EBFt n\u1ED1i \u0111\u01B0\u1EE3c.");
      }
      await chrome.storage.local.set(settings);
      toggleSettings(false);
      await flushPendingPages();
    } catch (error) {
      fail(toolUrlInput, errorText(error));
    } finally {
      saveBtn.disabled = false;
      saveBtn.classList.remove("loading");
    }
  });
  async function init() {
    const stored = await chrome.storage.local.get(["toolUrl", "apiKey"]);
    settings = { toolUrl: String(stored.toolUrl || ""), apiKey: String(stored.apiKey || "") };
    toolUrlInput.value = settings.toolUrl;
    apiKeyInput.value = settings.apiKey;
    void showPageHost();
    if (!await checkConnection()) toggleSettings(true);
  }
  void init();
})();
