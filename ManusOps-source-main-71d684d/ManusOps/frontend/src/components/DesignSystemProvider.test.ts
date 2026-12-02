import { describe, expect, it } from 'vitest'
import { createAppThemeConfig } from './designSystemTheme'

describe('createAppThemeConfig', () => {
  it('khớp token Aven theme sáng: chữ 13px, control 32px, bo 10px, focus xanh đậm', () => {
    const config = createAppThemeConfig('light')

    expect(config.token).toMatchObject({
      colorPrimary: '#40863a',
      colorText: '#171a17',
      fontSize: 13,
      controlHeight: 32,
      borderRadius: 10,
      colorTextSecondary: '#5c5e63',
      colorBorder: '#dedfdb',
      colorBorderSecondary: '#e2e3e3',
      colorBgElevated: '#fbfbfa',
      fontWeightStrong: 500,
    })
    expect(config.components?.Select).toMatchObject({ optionSelectedBg: '#eef6ea', optionSelectedFontWeight: 500 })
    expect(config.token?.fontFamily).toContain('Inter')
    expect(config.token?.fontFamily).not.toContain('Jakarta')
  })

  it('giao diện tối dùng thuật toán tối nhưng không đổi cỡ chữ', () => {
    const config = createAppThemeConfig('dark')

    expect(config.algorithm).toBeTruthy()
    expect(config.token?.fontSize).toBe(13)
    expect(config.token).toMatchObject({ colorText: '#ecebe8', colorTextSecondary: '#b9bab5', colorBgElevated: '#242522', fontWeightStrong: 500 })
    expect(config.components?.Select).toMatchObject({ optionSelectedBg: '#293c25' })
  })
})
