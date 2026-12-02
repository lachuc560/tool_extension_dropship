export function currencyNotice(product: { source: string; currency: string }): { text: string; hint: string } | null {
  if (product.currency === 'USD') return null

  let hint = 'Đổi tiền tệ trang về USD rồi bấm Đọc lại.'
  switch (product.source) {
    case 'Amazon':
      hint = 'Đổi tiền tệ ở menu ngôn ngữ/tiền tệ cạnh ô tìm kiếm (hoặc amazon.com/customer-preferences/edit) về USD rồi bấm Đọc lại.'
      break
    case 'Etsy':
      hint = 'Chọn vùng/tiền tệ ở cuối trang về USD rồi bấm Đọc lại.'
      break
    case 'AliExpress':
      hint = 'Chọn tiền tệ ở góc trên phải về USD rồi bấm Đọc lại.'
      break
  }

  return {
    text: `Trang đang hiện giá ${product.currency} do quy đổi theo IP. Giá vốn sẽ lưu theo ${product.currency}.`,
    hint,
  }
}
