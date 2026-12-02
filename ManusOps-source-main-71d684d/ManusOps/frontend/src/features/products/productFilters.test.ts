import { describe, expect, it } from 'vitest'
import type { Product } from '../../types'
import { filterProducts, productSourceOptions } from './productFilters'

function product(overrides: Partial<Product>): Product {
  return {
    id: crypto.randomUUID(),
    teamId: crypto.randomUUID(),
    sku: 'SKU-1',
    title: 'Default product',
    salePrice: 10,
    currency: 'USD',
    quantity: 1,
    status: 'Draft',
    hasUserEdits: false,
    imageProcessingStatus: 'Ready',
    aiProcessingStatus: 'Ready',
    enrichmentStatus: 'ReadyToList',
    aiSuggestedAspects: {},
    aiWarnings: [],
    canCreateListing: true,
    updatedAt: '2026-08-31T00:00:00Z',
    images: [],
    aspects: [],
    ...overrides,
  }
}

describe('product catalog filters', () => {
  const rows = [
    product({ source: 'Amazon', sku: 'AMZ-1', title: 'Coffee grinder' }),
    product({ source: 'Walmart', sku: 'WMT-1', title: 'Mixing bowl', enrichmentStatus: 'NeedsReview' }),
    product({ source: 'Amazon', sku: 'AMZ-2', title: 'Cotton shirt', podKind: 'TShirt2D' }),
    product({ source: null, sku: 'MANUAL-1', title: 'Manual item' }),
  ]

  it('combines source, enrichment and POD filters', () => {
    const result = filterProducts(rows, {
      search: '',
      sources: ['Amazon'],
      enrichment: 'ReadyToList',
      podKinds: ['TShirt2D'],
    })

    expect(result.map((item) => item.sku)).toEqual(['AMZ-2'])
  })

  it('matches search against source as well as title and SKU', () => {
    const result = filterProducts(rows, { search: 'walmart', sources: [], enrichment: '', podKinds: [] })

    expect(result.map((item) => item.sku)).toEqual(['WMT-1'])
  })

  it('returns unique source options in display order and omits manual products', () => {
    expect(productSourceOptions(rows)).toEqual(['Amazon', 'Walmart'])
  })
})
