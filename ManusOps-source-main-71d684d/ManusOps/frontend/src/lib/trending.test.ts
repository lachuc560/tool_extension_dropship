import { describe, expect, it } from 'vitest'
import { itemTitle, lookupLinks, originLabel, trendKeywords } from './trending'

describe('trending helpers', () => {
  it('builds lookup keywords from the eBay title without filler words', () => {
    expect(trendKeywords('NEW Rogaine Men Hair Treatment Solution - 2 fl oz (Free Shipping)')).toBe('Rogaine Men Hair Treatment Solution fl')
    expect(trendKeywords('SureFire G2X Pro Dual-Output LED Flashlight with Click Switch, Black')).toBe('SureFire G2X Pro Dual-Output LED Flashlight')
    expect(trendKeywords(null)).toBe('')
  })

  it('encodes keywords into every lookup link', () => {
    const links = lookupLinks('Rogaine Men 2 oz')
    expect(links.map((link) => link.id)).toEqual(['ebay-sold', 'terapeak', 'picclick', 'watchcount'])
    expect(links.find((link) => link.id === 'watchcount')!.url).toBe('https://www.watchcount.com/live/Rogaine%20Men%202%20oz/-/all?site=EBAY_US')
    expect(links.find((link) => link.id === 'ebay-sold')!.url).toContain('LH_Sold=1')
  })

  it('labels origin and title compactly', () => {
    expect(originLabel({ origin: 'ZikTrending', originName: null })).toBe('Trending ZIK')
    expect(originLabel({ origin: 'ZikAutopilot', originName: 'ManusOps · ManusOps Amazon · 10/10' })).toBe('Autopilot · ManusOps Amazon · 10/10')
    expect(itemTitle({ supplierTitle: null, ebayTitle: null, ebayItemId: '123' })).toBe('Listing 123')
  })
})
