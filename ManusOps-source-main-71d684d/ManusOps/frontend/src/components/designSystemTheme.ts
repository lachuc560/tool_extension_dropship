import type { ThemeConfig } from 'antd/es/config-provider'
import antTheme from 'antd/es/theme'
import type { Theme } from '../lib/theme'

/** Một font cho cả app (handoff Shopify mục 2.1): Inter. */
const FONT_STACK = "'Inter Variable', Inter, ui-sans-serif, system-ui, -apple-system, 'Segoe UI', sans-serif"

/**
 * Ant Select dùng cùng vai trò màu Aven với CSS để dropdown không lệch khỏi nền giấy.
 * Giữ focus xanh đậm riêng với sage đang chọn để viền nhỏ vẫn đủ tương phản.
 */
export function createAppThemeConfig(mode: Theme): ThemeConfig {
  const dark = mode === 'dark'

  return {
    algorithm: dark ? antTheme.darkAlgorithm : antTheme.defaultAlgorithm,
    cssVar: { prefix: 'manus' },
    hashed: false,
    token: {
      colorPrimary: dark ? '#7cd56e' : '#40863a',
      colorInfo: dark ? '#b3caff' : '#175eff',
      colorSuccess: dark ? '#9be3a5' : '#1c7e37',
      colorWarning: dark ? '#f1cd82' : '#94640e',
      colorError: dark ? '#ffb0a1' : '#d02713',
      colorText: dark ? '#ecebe8' : '#171a17',
      colorTextSecondary: dark ? '#b9bab5' : '#5c5e63',
      colorTextTertiary: dark ? '#9a9c97' : '#6c716c',
      colorTextQuaternary: dark ? '#9a9c97' : '#6c716c',
      colorBgBase: dark ? '#151614' : '#f6f5f3',
      colorBgContainer: dark ? '#1f201e' : '#ffffff',
      colorBgElevated: dark ? '#242522' : '#fbfbfa',
      colorBorder: dark ? '#50534b' : '#dedfdb',
      colorBorderSecondary: dark ? '#33342f' : '#e2e3e3',
      fontFamily: FONT_STACK,
      fontSize: 13,
      fontWeightStrong: 500,
      fontSizeSM: 12,
      fontSizeLG: 14,
      lineHeight: 20 / 13,
      borderRadius: 10,
      borderRadiusSM: 4,
      borderRadiusLG: 14,
      controlHeight: 32,
      controlHeightSM: 28,
      controlHeightLG: 38,
      motionDurationFast: '0.1s',
      motionDurationMid: '0.15s',
      motionDurationSlow: '0.2s',
    },
    components: {
      Select: {
        optionFontSize: 13,
        optionSelectedBg: dark ? '#293c25' : '#eef6ea',
        optionActiveBg: dark ? '#292b26' : '#f7f6f4',
        optionSelectedFontWeight: 500,
        optionHeight: 32,
        optionLineHeight: 20 / 13,
        multipleItemHeight: 24,
      },
    },
  }
}
