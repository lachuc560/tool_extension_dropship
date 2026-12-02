import { describe, expect, it } from 'vitest'
import { currencyNotice } from './popupNotice'

describe('currencyNotice', () => {
  it('does not warn when the page uses USD', () => {
    expect(currencyNotice({ source: 'Amazon', currency: 'USD' })).toBeNull()
  })

  it('warns about VND and explains how to change Amazon currency before reading again', () => {
    expect(currencyNotice({ source: 'Amazon', currency: 'VND' })).toEqual({
      text: 'Trang đang hiện giá VND do quy đổi theo IP. Giá vốn sẽ lưu theo VND.',
      hint: 'Đổi tiền tệ ở menu ngôn ngữ/tiền tệ cạnh ô tìm kiếm (hoặc amazon.com/customer-preferences/edit) về USD rồi bấm Đọc lại.',
    })
  })

  it('uses the general hint for a Website displaying GBP', () => {
    expect(currencyNotice({ source: 'Website', currency: 'GBP' })).toEqual({
      text: 'Trang đang hiện giá GBP do quy đổi theo IP. Giá vốn sẽ lưu theo GBP.',
      hint: 'Đổi tiền tệ trang về USD rồi bấm Đọc lại.',
    })
  })
})
