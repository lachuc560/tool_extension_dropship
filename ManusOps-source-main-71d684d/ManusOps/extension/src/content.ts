import { extractCsvRecord } from './csvRecord'
import { extractProductAsync } from './extract'

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type === 'EXTRACT_CSV') {
    extractCsvRecord()
      .then((record) => sendResponse({ ok: true, record }))
      .catch((error: unknown) => sendResponse({ ok: false, error: error instanceof Error ? error.message : 'Không đọc được biến thể.' }))
    return true
  }

  if (message?.type !== 'EXTRACT_PRODUCT') {
    return
  }

  // Walmart có thể phải đọc lại trang hiện tại (fetch) nên trả lời bất đồng bộ; return true giữ kênh tin nhắn mở.
  extractProductAsync()
    .then((product) => sendResponse({ ok: true, product }))
    .catch((error: unknown) => sendResponse({ ok: false, error: error instanceof Error ? error.message : 'Không lấy được sản phẩm.' }))
  return true
})
